using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Mitsuamia;
using Mitsuamia.Interop;

using static SourceGit.Interop.MimiBtvEditor;

namespace SourceGit.Interop
{
    /// <summary>
    /// bemtvi's editor (<c>MIMI_BTV_editor</c>) as an object of Mitsuamia's: the raw calls
    /// mitsuamia-gen made (<c>MimiBtvEditor.g.cs</c>), and the node Mitsuamia adopts for it,
    /// which is placed, focused and destroyed as any. Destroying it stops the editor.
    /// </summary>
    public sealed unsafe class Editor
    {
        /// <summary>How an editor starts: its create info, as C# takes it.</summary>
        public sealed record Options
        {
            public MimiEditorCreateFlagsBTV Flags { get; init; }
            public string ConfigDir { get; init; }
            public string File { get; init; }
            public string ShadaNamespace { get; init; }
            public string HostName { get; init; }
            public IReadOnlyList<string> EnabledCommands { get; init; } = [];
            public IReadOnlyList<string> DisabledCommands { get; init; } = [];
            public string Label { get; init; }
        }

        /// <summary>The editor's surface: lay it out as any node.</summary>
        public Node Node { get; }

        /// <summary>A plugin's <c>btv.host.send(name, payload)</c>, its payload as JSON.</summary>
        public event Action<string, string> MessageReceived;

        /// <summary>The editor quit (<c>:qa</c>): its node stays until the app destroys it.</summary>
        public event Action Exited;

        public Editor(Options options)
        {
            Application.VerifyAccess();
            MimiNode handle;
            var enabled = Pin(options.EnabledCommands);
            var disabled = Pin(options.DisabledCommands);
            try
            {
                fixed (byte* config = Utf8.PathBytes(options.ConfigDir))
                fixed (byte* file = Utf8.PathBytes(options.File))
                fixed (byte* shada = Utf8.Bytes(options.ShadaNamespace))
                fixed (byte* host = Utf8.Bytes(options.HostName))
                fixed (byte* label = Utf8.Bytes(options.Label))
                fixed (byte** enabledNames = enabled.Pointers)
                fixed (byte** disabledNames = disabled.Pointers)
                {
                    var info = new MimiEditorCreateInfoBTV
                    {
                        flags = options.Flags,
                        configDir = config,
                        file = file,
                        shadaNamespace = shada,
                        hostName = host,
                        enabledCommandCount = (uint)options.EnabledCommands.Count,
                        enabledCommandNames = enabledNames,
                        disabledCommandCount = (uint)options.DisabledCommands.Count,
                        disabledCommandNames = disabledNames,
                        label = label,
                    };
                    var result = mimiCreateEditorBTV(Application.Instance, &info, &handle);
                    if (result == MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED)
                        throw new InvalidOperationException("The editor is MIMI_BTV_editor's: enable it in ApplicationOptions.Extensions.");
                    MitsuamiException.ThrowIfFailed(result, nameof(mimiCreateEditorBTV));
                }
            }
            finally
            {
                enabled.Free();
                disabled.Free();
            }
            Node = Node.Adopt(handle);
            Node.RawEventReceived += OnRawEvent;
        }

        /// <summary>Whether it quit: every call but destroying its node fails now.</summary>
        public bool HasExited { get; private set; }

        /// <summary>An ex command, whatever mode it's in, as typed after <c>:</c>.</summary>
        public void RunCommand(string command)
        {
            fixed (byte* c = Utf8.Bytes(command))
                MitsuamiException.ThrowIfFailed(mimiRunEditorCommandBTV(Node.Handle, c), nameof(mimiRunEditorCommandBTV));
        }

        /// <summary><c>:qa</c>: refused while a buffer is unsaved.</summary>
        public void RequestQuit() =>
            MitsuamiException.ThrowIfFailed(mimiRequestEditorQuitBTV(Node.Handle), nameof(mimiRequestEditorQuitBTV));

        /// <summary><c>:qall!</c>, its exit sequence run.</summary>
        public void Quit() =>
            MitsuamiException.ThrowIfFailed(mimiQuitEditorBTV(Node.Handle), nameof(mimiQuitEditorBTV));

        /// <summary>
        /// Runs the Lua chunk <paramref name="code"/> with the JSON array
        /// <paramref name="argsJson"/> as its <c>...</c>, and gives what it returns (or what
        /// the promise it returns settles to) as JSON. What it raises fails the task with an
        /// <see cref="System.IO.IOException"/>; the node going first cancels it.
        /// </summary>
        public Task<string> ExecuteLuaAsync(string code, string argsJson = null, CancellationToken token = default)
        {
            var codeBytes = Utf8.Bytes(code);
            var argsBytes = Utf8.Bytes(argsJson);
            return Requests.Start(
                (userData, request) =>
                {
                    fixed (byte* c = codeBytes)
                    fixed (byte* a = argsBytes)
                        return mimiExecuteEditorLuaBTV(Node.Handle, c, a, userData, request);
                },
                e => Utf8.Read(((MimiEventDataEditorLuaAnsweredBTV*)e)->resultJson),
                failure: e => Utf8.Read(((MimiEventDataEditorLuaAnsweredBTV*)e)->message),
                token: token);
        }

        private void OnRawEvent(MimiEventDataBaseHeader* e)
        {
            if (e->type == MIMI_TYPE_EVENT_DATA_EDITOR_MESSAGE_RECEIVED_BTV)
            {
                var message = (MimiEventDataEditorMessageReceivedBTV*)e;
                MessageReceived?.Invoke(Utf8.Read(message->name), Utf8.Read(message->payloadJson));
            }
            else if (e->type == MIMI_TYPE_EVENT_DATA_EDITOR_EXITED_BTV)
            {
                HasExited = true;
                Exited?.Invoke();
            }
        }

        /// <summary>Strings as a C array, pinned until <see cref="Free"/>.</summary>
        private readonly struct PinnedStrings(byte*[] pointers, System.Runtime.InteropServices.GCHandle[] handles)
        {
            public byte*[] Pointers { get; } = pointers;

            public void Free()
            {
                foreach (var handle in handles)
                    handle.Free();
            }
        }

        private static PinnedStrings Pin(IReadOnlyList<string> strings)
        {
            var pointers = new byte*[Math.Max(strings.Count, 1)];
            var handles = new System.Runtime.InteropServices.GCHandle[strings.Count];
            for (var i = 0; i < strings.Count; i++)
            {
                handles[i] = System.Runtime.InteropServices.GCHandle.Alloc(Utf8.Bytes(strings[i]), System.Runtime.InteropServices.GCHandleType.Pinned);
                pointers[i] = (byte*)handles[i].AddrOfPinnedObject();
            }
            return new PinnedStrings(pointers, handles);
        }
    }
}
