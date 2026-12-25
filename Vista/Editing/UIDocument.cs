using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Vista.Editing
{
    public sealed record UIRevision(int Revision, string Author, string Label, DateTime At);
    public sealed record UIApplyResult(bool Ok, int Revision, string Error = null, string Code = null);

    /// <summary>What happened to the files outside the editor.</summary>
    public enum UIDiskState { Unchanged, Reloaded, Conflict }

    /// <summary>
    /// A Vista document open for editing: the two texts, their revisions, undo and saving. The text is the truth;
    /// nothing is ever written back from a parsed DOM. Thread safe, with the names of <c>SpecDocument</c>.
    /// </summary>
    public sealed class UIDocument : IDisposable
    {
        public const string RevisionConflict = "REVISION_CONFLICT";
        public const string Invalid = "INVALID";
        private const int HistoryLimit = 100;

        private readonly object _sync = new object();
        private readonly List<UIRevision> _history = new List<UIRevision>();
        private readonly List<UITexts> _undo = new List<UITexts>(), _redo = new List<UITexts>();
        private UITexts _texts, _disk;
        private bool _xmlBom, _cssBom;
        private Timer _recoveryTimer;

        public string XmlPath { get; }
        public string CssPath { get; }
        public string Xml { get { lock (_sync) return _texts.Xml; } }
        public string Css { get { lock (_sync) return _texts.Css; } }
        public UITexts Texts { get { lock (_sync) return _texts; } }
        public int Revision { get; private set; } = 1;
        /// <summary>The text differs from the files.</summary>
        public bool IsDirty { get { lock (_sync) return _texts != _disk; } }
        public string RecoveryDirectory { get; set; }

        public event Action<UIDocument, UIRevision> Changed;

        private UIDocument(string xmlPath, string cssPath)
        {
            XmlPath = Path.GetFullPath(xmlPath);
            CssPath = Path.GetFullPath(cssPath);
        }

        public static UIDocument Open(string xmlPath, string cssPath, string author = "")
        {
            var document = new UIDocument(xmlPath, cssPath);
            document._texts = document._disk = document.ReadDisk();
            document._history.Add(new UIRevision(1, author, "open", DateTime.UtcNow));
            return document;
        }

        public IReadOnlyList<UIRevision> History { get { lock (_sync) return _history.ToList(); } }
        public bool CanUndo { get { lock (_sync) return _undo.Count > 0; } }
        public bool CanRedo { get { lock (_sync) return _redo.Count > 0; } }

        /// <summary>Runs the edits in order as one undo step. Nothing changes when one of them fails.</summary>
        public UIApplyResult Apply(int baseRevision, IReadOnlyList<UIEdit> edits, string author, string label)
        {
            UIRevision info;
            lock (_sync)
            {
                if (baseRevision != Revision)
                    return new UIApplyResult(false, Revision, $"the document is at revision {Revision}, not {baseRevision}; read it again",
                        RevisionConflict);
                UITexts texts = _texts;
                try
                {
                    foreach (UIEdit edit in edits) texts = edit(texts);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
                {
                    return new UIApplyResult(false, Revision, ex.Message, Invalid);
                }
                if (texts == _texts) return new UIApplyResult(true, Revision);
                _undo.Add(_texts);
                if (_undo.Count > HistoryLimit) _undo.RemoveAt(0);
                _redo.Clear();
                info = Commit(texts, author, label);
            }
            Changed?.Invoke(this, info);
            return new UIApplyResult(true, info.Revision);
        }

        public UIApplyResult Apply(UIEdit edit, string author, string label) => Apply(Revision, new[] { edit }, author, label);

        public UIApplyResult Undo(string author) => Step(_undo, _redo, author, "undo");
        public UIApplyResult Redo(string author) => Step(_redo, _undo, author, "redo");

        private UIApplyResult Step(List<UITexts> from, List<UITexts> to, string author, string label)
        {
            UIRevision info;
            lock (_sync)
            {
                if (from.Count == 0) return new UIApplyResult(false, Revision, "nothing to " + label, Invalid);
                to.Add(_texts);
                UITexts texts = from[^1];
                from.RemoveAt(from.Count - 1);
                info = Commit(texts, author, label);
            }
            Changed?.Invoke(this, info);
            return new UIApplyResult(true, info.Revision);
        }

        private UIRevision Commit(UITexts texts, string author, string label)
        {
            _texts = texts;
            var info = new UIRevision(++Revision, author, label, DateTime.UtcNow);
            _history.Add(info);
            if (_history.Count > HistoryLimit) _history.RemoveAt(0);
            ScheduleRecovery();
            return info;
        }

        /// <summary>
        /// Writes both files through temporary ones. Refuses when a file changed outside the editor since it was read
        /// (see <see cref="CheckDisk"/>). When the second file fails, the first is put back.
        /// </summary>
        public UIApplyResult Save()
        {
            lock (_sync)
            {
                try
                {
                    if (ReadDisk() != _disk)
                        return new UIApplyResult(false, Revision, "the files changed outside the editor", RevisionConflict);
                    bool xml = _texts.Xml != _disk.Xml, css = _texts.Css != _disk.Css;
                    if (xml) Write(XmlPath, _texts.Xml, _xmlBom);
                    try
                    {
                        if (css) Write(CssPath, _texts.Css, _cssBom);
                    }
                    catch
                    {
                        if (xml) Write(XmlPath, _disk.Xml, _xmlBom);
                        throw;
                    }
                    _disk = _texts;
                    DeleteRecovery();
                    return new UIApplyResult(true, Revision);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return new UIApplyResult(false, Revision, ex.Message, Invalid);
                }
            }
        }

        /// <summary>Reloads files that changed outside the editor, unless there are unsaved edits: then it is a conflict.</summary>
        public UIDiskState CheckDisk()
        {
            UIRevision info;
            lock (_sync)
            {
                UITexts now;
                try { now = ReadDisk(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return UIDiskState.Unchanged; }
                if (now == _disk) return UIDiskState.Unchanged;
                if (now == _texts) { _disk = now; return UIDiskState.Unchanged; }
                if (_texts != _disk) return UIDiskState.Conflict;
                _disk = now;
                _undo.Add(_texts);
                _redo.Clear();
                info = Commit(now, "disk", "changed outside the editor");
            }
            Changed?.Invoke(this, info);
            return UIDiskState.Reloaded;
        }

        /// <summary>After a conflict: the next save overwrites the outside change.</summary>
        public void KeepMine() { lock (_sync) _disk = ReadDisk(); }

        /// <summary>After a conflict: takes the files (undo brings the edits back).</summary>
        public void LoadTheirs()
        {
            lock (_sync) _disk = _texts;
            CheckDisk();
        }

        private UITexts ReadDisk() => new UITexts(Read(XmlPath, out _xmlBom), Read(CssPath, out _cssBom));

        private static string Read(string path, out bool bom)
        {
            byte[] bytes = File.ReadAllBytes(path);
            bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            return Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        }

        private static void Write(string path, string text, bool bom)
        {
            string temp = path + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(bom));
            File.Move(temp, path, overwrite: true);
        }

        private void ScheduleRecovery()
        {
            if (RecoveryDirectory == null) return;
            _recoveryTimer ??= new Timer(_ => WriteRecovery());
            _recoveryTimer.Change(2000, Timeout.Infinite);
        }

        private string RecoveryPath(string file) => Path.Combine(RecoveryDirectory, Path.GetFileName(file) + ".uirecovery");

        public void WriteRecovery()
        {
            lock (_sync)
            {
                if (RecoveryDirectory == null || _texts == _disk) return;
                try
                {
                    Directory.CreateDirectory(RecoveryDirectory);
                    File.WriteAllText(RecoveryPath(XmlPath), _texts.Xml);
                    File.WriteAllText(RecoveryPath(CssPath), _texts.Css);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }

        private void DeleteRecovery()
        {
            if (RecoveryDirectory == null) return;
            try
            {
                File.Delete(RecoveryPath(XmlPath));
                File.Delete(RecoveryPath(CssPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        public void Dispose() => _recoveryTimer?.Dispose();
    }
}
