using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Obsidian.Setup;

// Checks of Tools/Setup against temporary folders: no network, no clone and no engine build.
// The FMOD copy is checked with the real DLLs when this PC has them.
int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAIL: " + name);
    passed++;
    Console.WriteLine("PASS: " + name);
}
void Fails(Action action, string message, string name)
{
    try { action(); }
    catch (SetupException ex) { Check(ex.Message.Contains(message), name); return; }
    throw new Exception("FAIL: " + name);
}

string temp = Path.Combine(Path.GetTempPath(), "obsidian-setup-checks-" + Guid.NewGuid().ToString("N"));
string NewFolder(string name) => Directory.CreateDirectory(Path.Combine(temp, name)).FullName;
string NewCheckout(string name, bool editor)
{
    string root = NewFolder(name);
    Directory.CreateDirectory(Path.Combine(root, "Engine", "Content"));
    File.WriteAllText(Path.Combine(root, "Engine", "Engine.csproj"), "");
    File.WriteAllText(Path.Combine(root, "Engine", "Content", "Content.mgcb"), "");
    if (editor)
    {
        Directory.CreateDirectory(Path.Combine(root, "Builds", "Anvil"));
        File.WriteAllText(Path.Combine(root, "Builds", "Anvil", "Anvil.exe"), "old");
    }
    return root;
}
var quiet = new Prompt(TextReader.Null, TextWriter.Null, automatic: true);

try
{
    Check(SetupOptions.Parse(["--dir", "x", "--yes"]).Directory == "x", "options are read");
    Fails(() => SetupOptions.Parse(["--dir"]), "needs a value", "a missing value is reported");
    Fails(() => SetupOptions.Parse(["--nope"]), "Unknown option", "an unknown option is reported");
    Fails(() => SetupOptions.Parse(["--ref", "-x"]), "branch or tag", "a ref can't be a git option");

    Check(Prerequisites.IsSdkListed("8.0.100 [C:\\x]\r\n10.0.203 [C:\\x]"), "a .NET 10 SDK is found");
    Check(!Prerequisites.IsSdkListed("8.0.100 [C:\\x]") && !Prerequisites.IsSdkListed(null), "older or no SDKs are not enough");

    string sums = new string('a', 64) + "  Anvil-1.2.3-win-x64.zip\r\n" + new string('b', 64) + "  other.exe\r\n";
    Check(Release.FindChecksum(sums, "Anvil-1.2.3-win-x64.zip") == new string('a', 64) && Release.FindChecksum(sums, "none.zip") == null, "checksums are found by name");
    string Asset(string name) => $$"""{"name":"{{name}}","browser_download_url":"https://example.test/{{name}}"}""";
    string Json(params string[] names) => $$"""{"tag_name":"v1.2.3","assets":[{{string.Join(",", names.Select(Asset))}}]}""";
    Check(Release.Parse(Json("anvil-mcp-1.2.3-win-x64.exe", "Anvil-1.2.3-win-x64.zip", "SHA256SUMS.txt")) is { Tag: "v1.2.3", ZipName: "Anvil-1.2.3-win-x64.zip" }, "a release's editor is found");
    Check(Release.Parse(Json("Anvil-1.2.3-win-x64.zip")) == null, "a release without checksums is not used");
    var latest = Release.Parse(Json("Anvil-1.2.3-win-x64.zip", "SHA256SUMS.txt", "obsidian-setup.exe"))!;
    Check(latest.SetupUrl == "https://example.test/obsidian-setup.exe", "a release's setup program is found");
    Check(latest.IsNewerThan(new Version(1, 2, 2, 0)) && !latest.IsNewerThan(new Version(1, 2, 3, 0))
        && !latest.IsNewerThan(new Version(1, 10, 0, 0)), "only a later version is an update");
    Check(SetupOptions.Parse(["--update", "--wait-pid", "42"]) is { Update: true, WaitPid: 42 }, "the update options are read");
    string file = Path.Combine(NewFolder("sum"), "f");
    File.WriteAllText(file, "x");
    Fails(() => Release.CheckFile(file, new string('0', 64)), "checksum", "a damaged download is refused");

    string checkout = NewCheckout("checkout", editor: true);
    Check(Checkout.FindAbove(Path.Combine(checkout, "Builds", "Anvil")) == checkout, "the checkout above a folder is found");
    string busy = NewFolder("busy");
    File.WriteAllText(Path.Combine(busy, "mine.txt"), "");
    Fails(() => new Checkout(busy).Clone("main"), "not empty", "a folder with other files is refused");

    string packed = NewFolder("zip/Anvil");
    File.WriteAllText(Path.Combine(packed, "Anvil.exe"), "new");
    string zip = Path.Combine(temp, "a.zip");
    ZipFile.CreateFromDirectory(Path.GetDirectoryName(packed)!, zip);
    new Checkout(checkout).Unpack(zip, NewFolder("unpack"), quiet);
    Check(File.ReadAllText(Path.Combine(checkout, "Builds", "Anvil", "Anvil.exe")) == "new", "the new editor is installed");
    Check(Directory.GetDirectories(Path.Combine(checkout, "Builds"), "Anvil-old-*").Length == 1, "the previous editor is kept");

    // The whole download, from a local server.
    using (var server = new HttpListener())
    {
        const string url = "http://127.0.0.1:47911/";
        server.Prefixes.Add(url);
        server.Start();
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(zip)));
        var serving = Task.Run(() =>
        {
            for (int i = 0; i < 4; i++)
            {
                var context = server.GetContext();
                byte[] body = context.Request.Url!.AbsolutePath switch
                {
                    "/zip" => File.ReadAllBytes(zip),
                    "/good" => System.Text.Encoding.ASCII.GetBytes(hash + "  a.zip\r\n"),
                    _ => System.Text.Encoding.ASCII.GetBytes(new string('0', 64) + "  a.zip\r\n"),
                };
                context.Response.OutputStream.Write(body);
                context.Response.Close();
            }
        });
        var target = new Checkout(NewCheckout("download", editor: false));
        Fails(() => target.InstallEditor(new Release("v1", "a.zip", url + "zip", url + "bad"), quiet), "checksum", "a download with the wrong checksum is not installed");
        Check(!File.Exists(target.EditorExe) && Directory.GetFileSystemEntries(Path.Combine(target.Root, "Builds")).Length == 0, "a refused download leaves nothing behind");
        target.InstallEditor(new Release("v1", "a.zip", url + "zip", url + "good"), quiet);
        Check(File.Exists(target.EditorExe), "a download with the right checksum is installed");
        serving.Wait();
    }

    // An update moves the source to the new tag without losing what the user changed.
    string origin = NewCheckout("origin", editor: false);
    void Git(string folder, params string[] args) => Check(Shell.Read("git", folder,
        ["-c", "user.name=check", "-c", "user.email=check@example.test", "-c", "core.autocrlf=false", .. args]) != null, "git " + args[0]);
    void Commit(string text, string tag)
    {
        File.WriteAllText(Path.Combine(origin, "engine.txt"), text);
        Git(origin, "add", "-A");
        Git(origin, "commit", "-q", "-m", tag);
        Git(origin, "tag", tag);
    }
    Git(origin, "init", "-q", "-b", "main");
    File.WriteAllText(Path.Combine(origin, "scene.txt"), "shipped");
    Commit("one", "v1.0.0");
    string clone = Path.Combine(temp, "installed");
    Git(temp, "clone", "-q", "--branch", "v1.0.0", origin, clone);
    Commit("two", "v1.1.0");
    var installed = new Checkout(clone);
    File.WriteAllText(Path.Combine(clone, "scene.txt"), "mine");
    installed.SwitchTo("v1.1.0");
    Check(installed.CurrentTag() == "v1.1.0" && File.ReadAllText(Path.Combine(clone, "scene.txt")) == "mine", "the source moves to the new tag and keeps local changes");
    Commit("three", "v1.2.0");
    File.WriteAllText(Path.Combine(clone, "engine.txt"), "mine");
    Fails(() => installed.SwitchTo("v1.2.0"), "changes of your own", "a change in the way stops the update");
    Check(installed.CurrentTag() == "v1.1.0" && File.ReadAllText(Path.Combine(clone, "engine.txt")) == "mine", "a stopped update changes nothing");
    Git(clone, "checkout", "-q", "--force", "-b", "work");
    Fails(() => installed.SwitchTo("v1.2.0"), "branch work", "a development branch is left alone");

    Check(Fmod.ParseVersion("2.2.25 (build 147536)") == Fmod.Version && Fmod.ParseVersion("2.3.5") == "2.03.05" && Fmod.ParseVersion("x") == null, "FMOD versions are read");
    string fake = NewFolder("fake");
    File.WriteAllText(Path.Combine(fake, "fmod.dll"), "not a dll");
    Fails(() => Fmod.Resolve(fake), "version unknown", "a file that isn't FMOD is refused");
    Check(!Fmod.Install(checkout, null, quiet, [fake], temp), "without FMOD setup goes on, without sound");
    Check(!Fmod.Install(checkout, null, new Prompt(new StringReader("n\n\ns\n"), TextWriter.Null, false), [], NewFolder("empty")), "FMOD can be skipped when asked");
    string downloads = NewFolder("downloads");
    File.WriteAllText(Path.Combine(downloads, "fmodstudioapi20306win-installer.exe"), "");
    Check(Fmod.FindInstaller(downloads) == null, "another FMOD version's installer is not offered");
    File.WriteAllText(Path.Combine(downloads, "fmodstudioapi20225win-installer.exe"), "");
    Check(Fmod.FindInstaller(downloads) != null, "the right FMOD installer is found");

    string? real = Fmod.DefaultFolders().FirstOrDefault(folder => Fmod.Problem(folder) == null);
    if (real == null) Console.WriteLine($"SKIP: FMOD {Fmod.Version} is not installed here, so copying it was not checked");
    else
    {
        Check(Fmod.Install(checkout, null, quiet, [real], temp) && Fmod.IsInstalled(checkout), "FMOD is copied to the source and the editor");
        string asked = NewCheckout("asked", editor: false);
        Check(Fmod.Install(asked, null, new Prompt(new StringReader($"n\n{fake}\n{Path.Combine(real, "fmod.dll")}\n"), TextWriter.Null, false), [], temp)
            && Fmod.IsInstalled(asked), "a wrong path is asked again and the right one is used");
        File.Delete(Path.Combine(checkout, "Builds", "Anvil", "fmodL.dll"));
        Check(Fmod.Install(checkout, null, quiet, [], temp) && Fmod.IsInstalled(checkout), "a missing DLL is restored from the source's copy");
    }
    Console.WriteLine($"All {passed} setup checks passed.");
    return 0;
}
finally
{
    foreach (string path in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories)) File.SetAttributes(path, FileAttributes.Normal);
    Directory.Delete(temp, true);
}
