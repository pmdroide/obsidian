using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Engine.Editor;
using Engine.Recources;
using ModelContextProtocol;

namespace Anvil.Mcp;

/// <summary>Owns one editor connection. DTO capture happens through the bridge, never by reading live scene lists.</summary>
public sealed class EditorAutomationService
{
    private readonly TimeSpan _commandTimeout;
    public EditorAutomationService(TimeSpan? commandTimeout = null) => _commandTimeout = commandTimeout ?? TimeSpan.FromSeconds(10);
    private sealed record Operation(string Fingerprint, Task<EditorAutomationResult> Task);
    private readonly object _gate = new();
    private readonly Dictionary<string, Operation> _operations = new(StringComparer.Ordinal);
    private readonly Queue<string> _recent = new();
    private IEditorBridge? _bridge;
    private CancellationTokenSource _lifetime = new();
    private volatile bool _enabled;
    private volatile bool _readOnly = true;
    private static readonly JsonSerializerOptions FingerprintJson = new() { IncludeFields = true };

    public string InstanceId { get; } = Guid.NewGuid().ToString("N");
    public bool ReadOnly { get => _readOnly; set => _readOnly = value; }
    public bool IsActive => _enabled;
    public bool HasBridge { get { lock (_gate) return _bridge != null; } }
    public string[] RecentOperations { get { lock (_gate) return _recent.ToArray(); } }

    public void AttachBridge(IEditorBridge bridge) { lock (_gate) _bridge = bridge; }

    public void Start()
    {
        lock (_gate)
        {
            if (_enabled) return;
            _lifetime.Dispose();
            _lifetime = new();
            _enabled = true;
        }
    }

    public void Stop(bool detach = false)
    {
        lock (_gate)
        {
            _enabled = false;
            _lifetime.Cancel();
            if (detach) _bridge = null;
        }
    }

    public EditorStatus Status(EditorAutomationState? state) => new(InstanceId, state != null, ReadOnly,
        state?.SceneGeneration, state?.Revision ?? 0, state?.CapturedAt, state?.SceneName, state?.ScenePath,
        state?.IsDirty ?? false, state?.Mode.ToString(), state?.SelectedId);

    public async Task<EditorStatus> GetStatusAsync(CancellationToken ct)
    {
        try { return Status((await CaptureAsync(ct)).State); }
        catch (McpException ex) when (ex.Message.StartsWith("EDITOR_NOT_READY:", StringComparison.Ordinal)) { return Status(null); }
    }

    public Task<EditorAutomationResult> CaptureAsync(CancellationToken ct) => RunAsync(null, new(), ct);

    public async Task<EditorWriteResult> WriteAsync(string requestId, EditorAutomationRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 128)
            throw new McpException("INVALID_ARGUMENT: requestId must contain 1 to 128 characters. Reuse it only to retry the same command.");
        if (string.IsNullOrWhiteSpace(request.SceneGeneration))
            throw new McpException("INVALID_ARGUMENT: sceneGeneration from editor_get_status is required.");
        var result = await RunAsync(requestId, request, ct);
        return WriteResult(requestId, result);
    }

    private EditorWriteResult WriteResult(string requestId, EditorAutomationResult result)
    {
        var target = result.State.Objects.FirstOrDefault(o => o.Id == result.ObjectId);
        return new(requestId, Status(result.State), result.ObjectId, result.ComponentInstanceId,
            target.Name == null ? null : EditorObject.From(target));
    }

    // ---- Material generation (materials_generate): a long job, polled with editor_get_operation ----

    private sealed record MaterialJob(string Fingerprint, Task<MaterialGenerationResult> Task);
    private readonly Dictionary<string, MaterialJob> _materialJobs = new(StringComparer.Ordinal);
    private const int MaxPendingMaterialJobs = 2;

    /// <summary>The generator runner; created on first use. Tests assign one with their own settings.</summary>
    public TexGenRunner? MaterialRunner { get; set; }

    /// <summary>The backend used when materials_generate names none (texgen.json defaultBackend).</summary>
    public string DefaultMaterialBackend => (MaterialRunner ??= new TexGenRunner()).Settings.DefaultBackend;

    /// <summary>
    /// Starts (or, for an identical retry, rejoins) a generation: texgen runs off the game thread, then the result is
    /// imported through the bridge. Returns at once with state "pending"; poll <see cref="GetOperation"/>.
    /// </summary>
    public EditorOperationStatus StartMaterialGeneration(string requestId, TexGenParams request, int? assignToId)
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 128)
            throw new McpException("INVALID_ARGUMENT: requestId must contain 1 to 128 characters. Reuse it only to retry the same command.");
        lock (_gate)
        {
            if (!_enabled) throw new McpException("EDITOR_NOT_READY: MCP is disabled or the editor is shutting down.");
            if (_bridge == null) throw new McpException("EDITOR_NOT_READY: Waiting for the engine bridge.");
            if (ReadOnly) throw new McpException("READ_ONLY: Disable Read-only in the editor MCP panel to allow commands.");
            string fingerprint = JsonSerializer.Serialize(new { request, assignToId }, FingerprintJson);
            if (_materialJobs.TryGetValue(requestId, out var old))
            {
                if (fingerprint != old.Fingerprint) throw new McpException("REQUEST_ID_CONFLICT: requestId was already used for different arguments.");
            }
            else
            {
                if (_materialJobs.Values.Count(j => !j.Task.IsCompleted) >= MaxPendingMaterialJobs)
                    throw new McpException("QUEUE_FULL: Two materials are already being generated. Wait for one to finish.");
                if (_materialJobs.Count >= 64)
                    _materialJobs.Remove(_materialJobs.First(p => p.Value.Task.IsCompleted).Key);
                _materialJobs.Add(requestId, new(fingerprint, RunMaterialJobAsync(_bridge, request, assignToId, _lifetime.Token)));
            }
        }
        return GetOperation(requestId);
    }

    private async Task<MaterialGenerationResult> RunMaterialJobAsync(IEditorBridge bridge, TexGenParams request, int? assignToId, CancellationToken ct)
    {
        await Task.Yield();
        var runner = MaterialRunner ??= new TexGenRunner();
        var generated = await runner.GenerateAsync(request, null, ct).ConfigureAwait(false);
        if (!generated.Success)
            throw new McpException($"{(generated.ErrorCode ?? "GENERATION_FAILED").ToUpperInvariant()}: {generated.ErrorMessage}");
        var imported = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.EnqueueImportGeneratedMaterial(generated.CacheDir!, (path, error) =>
        {
            if (path != null) imported.TrySetResult(path);
            else imported.TrySetException(new McpException("IMPORT_FAILED: " + (error ?? "unknown error")));
        }, assignToId);
        string material = await imported.Task.WaitAsync(TimeSpan.FromMinutes(5), ct).ConfigureAwait(false);
        return new(material, generated.Id, generated.FromCache,
            generated.Warnings.Select(w => new MaterialGenerationWarning(w.Code ?? "", w.Message ?? "")).ToArray());
    }

    // ---- Documents (models_*): not part of the scene, so they carry docId + baseRevision, not sceneGeneration ----

    private sealed record Retained(string Fingerprint, Lazy<object> Result);
    private readonly Dictionary<string, Retained> _documentWrites = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Retained> _imports = new(StringComparer.Ordinal);

    /// <summary>The bridge, for reads; <paramref name="write"/> also refuses while read-only.</summary>
    public IEditorBridge RequireBridge(bool write = false)
    {
        lock (_gate)
        {
            if (!_enabled) throw new McpException("EDITOR_NOT_READY: MCP is disabled or the editor is shutting down.");
            if (_bridge == null) throw new McpException("EDITOR_NOT_READY: Waiting for the engine bridge.");
            if (write && ReadOnly) throw new McpException("READ_ONLY: Disable Read-only in the editor MCP panel to allow commands.");
            return _bridge;
        }
    }

    private static T Retain<T>(Dictionary<string, Retained> kept, string requestId, object arguments, Func<T> run) where T : class
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 128)
            throw new McpException("INVALID_ARGUMENT: requestId must contain 1 to 128 characters. Reuse it only to retry the same command.");
        string fingerprint = JsonSerializer.Serialize(arguments, FingerprintJson);
        Retained? entry;
        lock (kept)
        {
            if (kept.TryGetValue(requestId, out entry))
            {
                if (entry.Fingerprint != fingerprint)
                    throw new McpException("REQUEST_ID_CONFLICT: requestId was already used for different arguments.");
            }
            else
            {
                if (kept.Count >= 256) kept.Remove(kept.Keys.First());
                kept.Add(requestId, entry = new(fingerprint, new Lazy<object>(() => run())));
            }
        }
        return (T)entry.Result.Value;
    }

    /// <summary>Runs a document write once per requestId; an identical retry gets the same answer.</summary>
    public T DocumentWrite<T>(string requestId, object arguments, Func<T> run) where T : class
    {
        RequireBridge(write: true);
        return Retain(_documentWrites, requestId, arguments, run);
    }

    /// <summary>Imports a model document; returns at once, poll <see cref="GetOperation"/>.</summary>
    public EditorOperationStatus StartModelImport(string requestId, string docId, int revision, string spec, Action onStored,
        IReadOnlyList<string>? paintFolders = null)
    {
        var bridge = RequireBridge(write: true);
        Retain(_imports, requestId, new { docId, revision }, () =>
        {
            var done = new TaskCompletionSource<ModelImportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            bridge.EnqueueImportGeneratedModel(spec, result =>
            {
                if (result.Ok)
                {
                    onStored();
                    done.TrySetResult(new(result.ModelKey, result.Reimported, result.Report));
                }
                else done.TrySetException(new McpException("IMPORT_FAILED: " + (result.Error ??
                    string.Join("; ", result.Report?.Errors.Take(5) ?? Enumerable.Empty<Engine.Recources.SpecDocuments.SpecIssue>()))));
            }, paintFolders);
            return done.Task;
        });
        return GetOperation(requestId);
    }

    public EditorOperationStatus GetOperation(string requestId)
    {
        lock (_imports)
        {
            if (_imports.TryGetValue(requestId, out var import))
            {
                var task = (Task<ModelImportResult>)import.Result.Value;
                if (!task.IsCompleted) return new(requestId, "pending", null, null);
                return task.IsCompletedSuccessfully ? new(requestId, "completed", null, null, Model: task.Result)
                    : new(requestId, "failed", null, task.Exception?.GetBaseException().Message ?? "Cancelled.");
            }
        }
        lock (_gate)
        {
            if (_materialJobs.TryGetValue(requestId, out var job))
            {
                if (!job.Task.IsCompleted) return new(requestId, "pending", null, null);
                if (job.Task.IsCompletedSuccessfully) return new(requestId, "completed", null, null, job.Task.Result);
                return new(requestId, job.Task.IsCanceled ? "cancelled" : "failed", null,
                    job.Task.Exception?.GetBaseException().Message ?? "Cancelled before it finished.");
            }
            if (!_operations.TryGetValue(requestId, out var operation))
                throw new McpException("OPERATION_NOT_FOUND: No retained command has that requestId. Do not blindly retry an unknown write.");
            if (!operation.Task.IsCompleted) return new(requestId, "pending", null, null);
            if (operation.Task.IsCompletedSuccessfully) return new(requestId, "completed", WriteResult(requestId, operation.Task.Result), null);
            return new(requestId, operation.Task.IsCanceled ? "cancelled" : "failed", null,
                operation.Task.Exception?.GetBaseException().Message ?? "Command cancelled before execution.");
        }
    }

    private async Task<EditorAutomationResult> RunAsync(string? requestId, EditorAutomationRequest request, CancellationToken ct)
    {
        Task<EditorAutomationResult> task;
        CancellationTokenSource? requestLifetime = null;
        lock (_gate)
        {
            if (!_enabled) throw new McpException("EDITOR_NOT_READY: MCP is disabled or the editor is shutting down.");
            if (_bridge == null) throw new McpException("EDITOR_NOT_READY: Waiting for the engine bridge.");
            if (requestId != null && ReadOnly) throw new McpException("READ_ONLY: Disable Read-only in the editor MCP panel to allow commands.");
            string fingerprint = JsonSerializer.Serialize(request, FingerprintJson);
            if (requestId != null && _operations.TryGetValue(requestId, out var old))
            {
                if (fingerprint != old.Fingerprint) throw new McpException("REQUEST_ID_CONFLICT: requestId was already used for different arguments.");
                task = old.Task;
            }
            else
            {
                // Retain up to 256 commands for this running editor. Never evict an in-flight command.
                if (requestId != null && _operations.Count >= 256)
                {
                    string? completed = _operations.FirstOrDefault(p => p.Value.Task.IsCompleted).Key;
                    if (completed == null) throw new McpException("QUEUE_FULL: Too many outstanding commands.");
                    _operations.Remove(completed);
                }
                requestLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, ct);
                requestLifetime.CancelAfter(_commandTimeout);
                task = _bridge.ExecuteAutomationAsync(request, requestLifetime.Token, () => _enabled && !ReadOnly);
                if (requestId != null) _operations.Add(requestId, new(fingerprint, task));
                // Observe results even when the HTTP caller disconnected or stopped waiting.
                _ = ObserveAsync(task, requestLifetime, requestId);
            }
        }
        try { return await task.WaitAsync(_commandTimeout, ct).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            throw new McpException(requestId == null ? "EDITOR_NOT_READY: The engine did not respond before the timeout."
                : $"OPERATION_PENDING: Timed out waiting for {requestId}. Query editor_get_operation; a timeout does not undo a command.");
        }
        catch (EditorAutomationException ex) { throw new McpException($"{ex.Code}: {ex.Message}"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new McpException(requestId == null ? "EDITOR_NOT_READY: The engine did not respond or MCP was stopped."
                : "COMMAND_CANCELLED: The command was cancelled before execution or MCP was stopped.");
        }
    }

    private async Task ObserveAsync(Task<EditorAutomationResult> task, CancellationTokenSource lifetime, string? requestId)
    {
        string outcome;
        try
        {
            var result = await task.ConfigureAwait(false);
            outcome = "completed";
        }
        catch (Exception ex) { outcome = ex is OperationCanceledException ? "cancelled" : ex is EditorAutomationException ae ? ae.Code : "failed"; }
        finally { lifetime.Dispose(); }
        if (requestId != null)
            lock (_gate)
            {
                // Do not log untrusted arguments, access tokens, or request IDs.
                _recent.Enqueue($"{DateTime.Now:HH:mm:ss} Command {outcome}");
                while (_recent.Count > 20) _recent.Dequeue();
            }
    }
}
