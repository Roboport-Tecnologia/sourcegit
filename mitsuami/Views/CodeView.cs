using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

using Mitsuamia;

using SourceGit.Interop;

namespace SourceGit.Views
{
    /// <summary>
    /// The code view: an embedded bemtvi, bemtvi's <c>MIMI_BTV_editor</c> in the app's
    /// libmitsuami (<c>codeview/</c>). Its features are Lua plugins in
    /// <c>codeview/editor/</c>; this class only carries calls to them as JSON. An editor that quits (<c>:q</c>) comes back with what it showed: the
    /// pane it's in is the app's to close.
    /// </summary>
    public sealed class CodeView
    {
        /// <summary>Fills what its parent has left.</summary>
        public Node Node { get; }

        private static readonly List<CodeView> s_live = [];

        // Across editors, as each diff has its own: a failed install isn't run again for
        // every file. Until the next launch, which may have the network back.
        private static readonly HashSet<string> s_triedGrammars = [];

        private Editor _editor;
        private (string Module, string Function, string Json)? _showing;
        private readonly string _file;

        /// <param name="file">The one file it edits, or none: it only shows its plugins' views.</param>
        public CodeView(string file = null)
        {
            _file = file;
            var holder = new Column { AlignItems = Align.Stretch, Grow = 1, MinHeight = 0, MinWidth = 0 };
            Node = holder;
            s_live.Add(this);
            holder.Destroyed += () =>
            {
                s_live.Remove(this);
                _editor = null;
            };
            Start();
        }

        /// <summary>Upstream's text diff, by the <c>sourcegit-diff</c> plugin.</summary>
        /// <param name="actions">What can be done to its lines, as the plugin's menu shows them
        /// (<c>stage</c>, <c>unstage</c> or <c>discard</c>, with their labels).</param>
        /// <param name="place">For one of several shown in turn, as a file's revisions: each comes
        /// back where it was left, and starts at the top of the file.</param>
        public void ShowDiff(string path, Models.TextDiff diff, (string Action, string Label)[] actions = null, string place = null)
        {
            var spec = JsonNode.Parse(DiffJson(path, diff)).AsObject();
            // Added as JsonNodes here and below: JsonArray's generic Add needs
            // reflection, which AOT apps don't have.
            var entries = new JsonArray();
            foreach (var (action, label) in actions ?? [])
                entries.Add((JsonNode)new JsonObject { ["action"] = action, ["label"] = label });
            spec["actions"] = entries;
            if (place != null)
                spec["place"] = place;
            _showing = ("sourcegit-diff", "show", spec.ToJsonString());
            Send();
        }

        /// <summary>A file as a revision has it, by the <c>sourcegit-file</c> plugin.</summary>
        /// <param name="place">As <see cref="ShowDiff"/>'s.</param>
        public void ShowFile(string path, string text, string place = null)
        {
            var spec = new JsonObject { ["path"] = path, ["text"] = text };
            if (place != null)
                spec["place"] = place;
            _showing = ("sourcegit-file", "show", spec.ToJsonString());
            Send();
        }

        /// <summary>A message to edit, by the <c>sourcegit-message</c> plugin.</summary>
        internal void ShowMessage(string json)
        {
            KeepMessage(json);
            Send();
        }

        /// <summary>What a new editor starts on after <c>:q</c>, with this one already there.</summary>
        internal void KeepMessage(string json) => _showing = ("sourcegit-message", "show", json);

        /// <summary>A conflicted file, by the <c>sourcegit-conflict</c> plugin. Each choice shows
        /// it again.</summary>
        internal void ShowConflict(string json)
        {
            _showing = ("sourcegit-conflict", "show", json);
            Send();
        }

        /// <summary>The diff's cursor to a change: first, prev, next or last.</summary>
        public void GoToChange(string where) =>
            CallPlugin("sourcegit-diff", "go_to", new JsonObject { ["where"] = where }.ToJsonString());

        /// <summary>What a plugin said (its name and JSON), on the UI thread.</summary>
        public event Action<string, string> PluginEvent;

        /// <summary>The editors running, for tests.</summary>
        internal static IReadOnlyList<CodeView> Live => s_live;

        /// <summary>This editor, for tests.</summary>
        internal Editor Editor => _editor;

        /// <summary>Upstream's blame, by the <c>sourcegit-blame</c> plugin.</summary>
        public void ShowBlame(string path, Models.BlameData blame)
        {
            var lines = new JsonArray();
            foreach (var line in blame.LineInfos)
            {
                lines.Add((JsonNode)new JsonObject
                {
                    ["sha"] = line.CommitSHA,
                    ["author"] = line.Author,
                    ["time"] = Models.DateTimeFormat.Format(line.Timestamp, true),
                    ["file"] = line.File,
                    ["first"] = line.IsFirstInGroup,
                });
            }
            _showing = ("sourcegit-blame", "show", new JsonObject { ["path"] = path, ["text"] = blame.Content, ["lines"] = lines }.ToJsonString());
            Send();
        }

        /// <summary>What <c>sourcegit-diff</c> takes; <c>codeview/fixtures/</c>
        /// has examples. Its spans are 0-based, end-exclusive bytes, where
        /// upstream's are inclusive UTF-16 units.</summary>
        internal static string DiffJson(string path, Models.TextDiff diff)
        {
            var lines = new JsonArray();
            foreach (var line in diff.Lines)
            {
                var entry = new JsonObject
                {
                    ["kind"] = line.Type switch
                    {
                        Models.TextDiffLineType.Added => "added",
                        Models.TextDiffLineType.Deleted => "deleted",
                        Models.TextDiffLineType.Indicator => "indicator",
                        _ => "normal",
                    },
                    // Git's text may end in a CR, which a line of the editor can't hold.
                    ["text"] = line.Content.TrimEnd('\r', '\n'),
                    ["old"] = line.OldLineNumber,
                    ["new"] = line.NewLineNumber,
                };
                if (line.Highlights.Count > 0)
                {
                    var spans = new JsonArray();
                    foreach (var range in line.Highlights)
                    {
                        var end = Math.Min(range.End + 1, line.Content.Length);
                        var start = Math.Min(range.Start, end);
                        var first = Encoding.UTF8.GetByteCount(line.Content.AsSpan(0, start));
                        spans.Add((JsonNode)new JsonArray(first, Encoding.UTF8.GetByteCount(line.Content.AsSpan(0, end))));
                    }
                    entry["spans"] = spans;
                }
                lines.Add((JsonNode)entry);
            }
            return new JsonObject { ["path"] = path, ["lines"] = lines }.ToJsonString();
        }

        /// <summary>The Code View preferences changed: the editors showing
        /// follow them at once.</summary>
        public static void SettingsChanged()
        {
            foreach (var view in s_live)
                view.ApplySettings();
        }

        /// <summary>What <c>sourcegit-settings</c> takes.</summary>
        internal static string SettingsJson()
        {
            var pref = ViewModels.Preferences.Instance;
            var port = PortSettings.Instance;
            return new JsonObject
            {
                ["mode"] = port.EditorMode,
                ["font"] = pref.MonospaceFontFamily ?? "",
                ["font_size"] = pref.EditorFontSize,
                ["colorscheme"] = port.EditorColorscheme,
                ["tab_width"] = pref.EditorTabWidth,
                ["relative_numbers"] = port.EditorRelativeNumbers,
                // Go to line's prompt; the range keeps its {0} and {1} for the plugin.
                ["labels"] = new JsonObject
                {
                    ["go_to_line"] = App.Text("GotoLine"),
                    ["range"] = App.Text("GotoLine.Range"),
                },
            }.ToJsonString();
        }

        /// <summary>What <c>sourcegit-grammars</c> takes.</summary>
        internal static string GrammarsJson()
        {
            var tried = new JsonArray();
            foreach (var lang in s_triedGrammars)
                tried.Add((JsonNode)lang);
            return new JsonObject { ["enabled"] = PortSettings.Instance.EditorInstallGrammars, ["tried"] = tried }.ToJsonString();
        }

        private void ApplySettings()
        {
            CallPlugin("sourcegit-settings", "apply", SettingsJson());
            CallPlugin("sourcegit-grammars", "configure", GrammarsJson());
            CallPlugin("sourcegit-diff", "layout", LayoutJson());
            // The preferences set every window's numbers, and a message box has none.
            if (_file != null)
                CallPlugin("sourcegit-message", "dress", "null");
        }

        /// <summary>What <c>sourcegit-diff</c>'s layout takes: the diff view's
        /// toolbar, which the editors showing follow at once.</summary>
        internal static string LayoutJson()
        {
            var port = PortSettings.Instance;
            return new JsonObject
            {
                ["context"] = port.EditorDiffContext,
                ["all"] = port.EditorDiffAllLines,
                ["side_by_side"] = ViewModels.Preferences.Instance.UseSideBySideDiff,
                ["wrap"] = ViewModels.Preferences.Instance.EnableDiffViewWordWrap,
                ["syntax"] = ViewModels.Preferences.Instance.UseSyntaxHighlighting,
                ["hidden_symbols"] = ViewModels.Preferences.Instance.ShowHiddenSymbolsInDiffView,
            }.ToJsonString();
        }

        /// <summary>The name plugins see as <c>btv.host.name()</c>.</summary>
        private const string HostName = "sourcegit";

        /// <summary>Calls <c>require(module)[function](json decoded)</c>, to its result as JSON.</summary>
        private const string CallChunk = "local module, name, json = ...; " +
            "return btv.json.encode(require(module)[name](btv.json.decode(json)) or btv.json.null)";

        /// <summary>An editor on <c>codeview-editor/</c>, its whole config, in bemtvi's
        /// views-only lockdown: it shows what its plugins put in views, or edits the one
        /// file it's given (a commit message), and persists nothing. It shares nothing with
        /// the user's bemtvi but its grammars (<c>:TSInstall</c>, which
        /// <c>sourcegit-grammars</c> runs).</summary>
        private void Start()
        {
            _editor = new Editor(new Editor.Options
            {
                Flags = MimiEditorCreateFlagsBTV.MIMI_EDITOR_CREATE_VIEWS_ONLY_BIT_BTV,
                ConfigDir = Path.Combine(AppContext.BaseDirectory, "codeview-editor"),
                File = _file,
                HostName = HostName,
                EnabledCommands = ["TSInstall"],
            });
            var editor = _editor;
            // After the editor's own event, which is still being dispatched.
            editor.MessageReceived += (name, json) => Application.Post(() => OnEvent(editor, name, json));
            editor.Exited += () => Application.Post(() => OnEvent(editor, "exit", "null"));
            editor.Node.Grow = 1;
            editor.Node.MinHeight = 0;
            ((Column)Node).Add(editor.Node);
            ApplySettings();
            Send();
        }

        private void Send()
        {
            if (_showing is { } call)
                CallPlugin(call.Module, call.Function, call.Json);
        }

        internal void CallPlugin(string module, string function, string json)
        {
            if (_editor is not { HasExited: false } editor)
                return;
            var args = new JsonArray((JsonNode)module, (JsonNode)function, (JsonNode)json).ToJsonString();
            _ = Run(editor.ExecuteLuaAsync(CallChunk, args));

            static async Task Run(Task<string> call)
            {
                try
                {
                    await call;
                }
                catch (OperationCanceledException)
                {
                    // The editor went first: its pane closed.
                }
                catch (Exception e)
                {
                    Native.OS.LogException(new InvalidOperationException($"Code view: {e.Message}", e));
                }
            }
        }

        private void OnEvent(Editor from, string name, string json)
        {
            if (_editor != from || _editor == null)
                return;
            PluginEvent?.Invoke(name, json);
            switch (name)
            {
                case "exit":
                    _editor.Node.Destroy();
                    _editor = null;
                    Start();
                    break;
                // The others remember this language had no grammar.
                case "grammar_ready":
                    foreach (var other in s_live)
                    {
                        if (other != this)
                            other.CallPlugin("sourcegit-grammars", "ready", json);
                    }
                    break;
                case "grammar_install":
                    if (JsonNode.Parse(json)?["lang"]?.GetValue<string>() is { } lang)
                        s_triedGrammars.Add(lang);
                    break;
                case "error":
                    Native.OS.LogException(new InvalidOperationException($"Code view: {json}"));
                    break;
            }
        }
    }
}
