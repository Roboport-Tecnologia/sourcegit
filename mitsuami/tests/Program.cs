using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Tests
{
    /// <summary>Runs every test in the app, on its thread. An argument runs only the tests
    /// with it in their name.</summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            // Before anything reads them: the user's preferences and git config stay out of it.
            var home = Directory.CreateTempSubdirectory("sourcegit-tests-").FullName;
            Environment.SetEnvironmentVariable("HOME", home);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(home, ".config"));
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(home, ".local/share"));
            Environment.SetEnvironmentVariable("XDG_CACHE_HOME", Path.Combine(home, ".cache"));
            Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", Path.Combine(home, "gitconfig"));
            Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
            File.WriteAllText(Path.Combine(home, "gitconfig"), "[user]\n\tname = Test\n\temail = test@example.com\n[init]\n\tdefaultBranch = main\n");

            Native.OS.SetupBasicDirectories();
            // Windows takes them from the known folder (%APPDATA%), which no variable moves.
            if (OperatingSystem.IsWindows())
            {
                Native.OS.BasicDirectories.ConfigDir = Path.Combine(home, "config");
                Native.OS.BasicDirectories.CacheDir = Path.Combine(home, "cache");
                Directory.CreateDirectory(Native.OS.BasicDirectories.ConfigDir);
                Directory.CreateDirectory(Native.OS.BasicDirectories.CacheDir);
            }
            if (!Native.OS.BasicDirectories.ConfigDir.StartsWith(home, StringComparison.Ordinal))
                throw new InvalidOperationException($"Tests would use the user's preferences: {Native.OS.BasicDirectories.ConfigDir}");
            Native.OS.SetupApp(new Avalonia.AppBuilder());
            Native.OS.GitExecutable = Native.OS.FindGitExecutable();
            ViewModels.Preferences.Instance.UseFullTextDiff = true;
            App.SetLocale("en_US");
            Models.AvatarManager.Instance.Start();
            var tests = new List<(string Name, Func<Task> Run)>();
            tests.AddRange(PathDataTests.All());
            tests.AddRange(ChunkTests.All());
            tests.AddRange(DiffViewTests.All());
            tests.AddRange(BlameTests.All());
            tests.AddRange(MessageTests.All());
            tests.AddRange(DetailsWindowTests.All());
            tests.AddRange(MergeEditorTests.All());

            var failed = 0;
            var ran = 0;
            // As the app does (Program.Main), but shown: what a handler throws doesn't end the run.
            Mitsuamia.Application.UnhandledException += e => Console.WriteLine($"  unhandled: {e}");
            Mitsuamia.Application.Run(SourceGit.Program.Options with { Id = "com.sourcegit-scm.SourceGit.Tests", Extensions = [.. SourceGit.Program.Options.Extensions, "MIMI_ROP_testing"] }, async () =>
            {
                // The app ends with its last window: this one stays while the tests open and
                // close theirs.
                var stays = new Mitsuamia.Window("Tests", new Mitsuamia.Size(200, 100));
                foreach (var (name, run) in tests)
                {
                    if (args.Length > 0 && !args.Any(name.Contains))
                        continue;
                    ran++;
                    try
                    {
                        await run();
                        Console.WriteLine($"  ok    {name}");
                    }
                    catch (Exception e)
                    {
                        failed++;
                        Console.WriteLine($"  FAIL  {name}\n        {e.Message}");
                        Console.WriteLine(e.StackTrace);
                    }
                }
                stays.Close();
                Mitsuamia.Application.Exit();
            });
            Console.WriteLine($"{ran - failed} passed, {failed} failed");
            try
            {
                Directory.Delete(home, true);
            }
            catch (IOException)
            {
                // An editor still closing: it's in the system's temporary directory.
            }
            // Editors and watchers still run on other threads: nothing else ends them.
            Environment.Exit(failed == 0 && ran > 0 ? 0 : 1);
            return 1;
        }
    }
}
