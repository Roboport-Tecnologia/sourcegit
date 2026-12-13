# SourceGit - Opensource Git GUI client.

[![stars](https://img.shields.io/github/stars/sourcegit-org/sourcegit.svg)](https://github.com/sourcegit-org/sourcegit/stargazers)
[![forks](https://img.shields.io/github/forks/sourcegit-org/sourcegit.svg)](https://github.com/sourcegit-org/sourcegit/forks)
[![license](https://img.shields.io/github/license/sourcegit-org/sourcegit.svg)](LICENSE)
[![latest](https://img.shields.io/github/v/release/sourcegit-org/sourcegit.svg)](https://github.com/sourcegit-org/sourcegit/releases/latest)
[![downloads](https://img.shields.io/github/downloads/sourcegit-org/sourcegit/total)](https://github.com/sourcegit-org/sourcegit/releases)

## This fork: SourceGit on mitsuami

This is the `mitsuami` branch of [Roboport-Tecnologia/sourcegit](https://github.com/Roboport-Tecnologia/sourcegit). It ports SourceGit from Avalonia to [mitsuami](https://github.com/Roboport-Tecnologia/mitsuami), a declarative UI library that renders with each platform's own controls: AppKit on macOS, WinUI 3 on Windows, and GTK 4 (libadwaita) or Qt Quick with Kirigami (KDE Plasma) on Linux. A button is an `NSButton` on macOS and a `gtk::Button` on GNOME, so it looks and behaves like the platform's other buttons. Spacing, menus, sheets, trees and the light/dark appearance also come from the platform.

The port is a proof of concept. It also serves as the first real app for [mitsuamia](https://github.com/Roboport-Tecnologia/mitsuamia), mitsuami's C# bindings. Most of the app is left alone:

* **Upstream's code is compiled as is.** `src/Models`, `src/ViewModels`, `src/Commands`, `src/AI` and `src/Native` build unchanged into the port (`mitsuami/SourceGit.Mitsuami.csproj`). Small stand-ins for the Avalonia types they use live in `mitsuami/Shims`. Locales and icons are upstream's, embedded.
* **Only the views are new.** `mitsuami/Views` replaces the `.axaml` views with mitsuami ones, built on the same view models, with mitsuamia's classes: one per kind of native control, generated from mitsuami's C API (`mimi*`). A few helpers sit beside them in `mitsuami/`: upstream's icons (`Icons.cs`, read by the port's own SVG path parser, `PathData.cs`, since mitsuami's canvas and icons take moves, lines and curves), bindings that run code when a view model changes (`Bind.cs`), keys on any node that takes them (`KeyBindings.cs`) and the spacing every view shares (`Metrics.cs`).
* **The code views are an embedded editor.** Diffs, blame, file contents, the merge editor and the commit message box run in [bemtvi](https://github.com/bemtvi/bemtvi), a vim-style editor with modeless, vim and helix modes, through its extension of mitsuami's C API (`MIMI_BTV_editor`). Its features are Lua plugins in `mitsuami/codeview`, which has its own [README](mitsuami/codeview/README.md).
* **Upstream merges stay easy.** Upstream releases are merged into this branch regularly. Upstream's Avalonia app and workflows are left as they are.

The port keeps its preferences in a `SourceGit.Mitsuami` folder next to upstream's. On first run it starts with a copy of upstream's `preference.json` and `external_editors.json`, so both apps can be installed side by side. Port-only settings (editor mode, colorscheme, diff context…) go in `mitsuami.json` in the same folder.

### Getting it

Pre-built packages are published as the [`edge`](https://github.com/Roboport-Tecnologia/sourcegit/releases/tag/edge) pre-release. Each run of `.github/workflows/edge.yml` replaces it:

| Platform | Package                                                      |
|----------|--------------------------------------------------------------|
| macOS    | `SourceGit-mitsuami-macos-{arm64,x86_64}.dmg`                |
| Windows  | `SourceGit-mitsuami-windows-x86_64.zip`                      |
| Linux    | `SourceGit-mitsuami-linux-x86_64-{gtk,kde}.AppImage`         |

### Building it

The port builds against sibling checkouts of [mitsuami](https://github.com/Roboport-Tecnologia/mitsuami) (branch `c-api`), [mitsuamia](https://github.com/Roboport-Tecnologia/mitsuamia), [mitsuami-extras](https://github.com/Roboport-Tecnologia/mitsuami-extras) (branch `c-header`) and [bemtvi](https://github.com/bemtvi/bemtvi) (branch `mimi-editor-extension`), placed next to this repository:

```
work/
├── sourcegit/        (this repository, on the mitsuami branch)
├── mitsuami/
├── mitsuamia/
├── mitsuami-extras/
└── bemtvi/
```

It was last checked against mitsuami `c631249`, mitsuamia `91d98f8`, mitsuami-extras `76ccdfc` and bemtvi `3d2f26f5`. Those branches move together while mitsuami's C API is a pre-release: the port's library patches bemtvi's and extras' mitsuami to the sibling checkout, so the three have to agree.

The app's native library is its own libmitsuami (`mitsuami/codeview`): mitsuami's C API with the platform's extensions, extras and bemtvi's editor in one library, as an extension has to be in mitsuami's. With the .NET 10 SDK and Rust installed (`rustup` picks the toolchain pinned in `mitsuami/codeview/rust-toolchain.toml`), this builds it and runs the port:

```sh
./mitsuami/codeview/run-port.sh [repository]     # Linux / macOS
.\mitsuami\codeview\run-port.ps1 [repository]    # Windows
```

`./mitsuami/codeview/test.sh` runs the port's tests without opening a window on the desktop: the code view's Lua plugin specs, then the C# views in the app itself with the real editor and real git, on a private Broadway display (GTK's in-memory one, so Linux with `gtk4-broadwayd`). The C# tests find controls by their accessible names, press them and close windows as the user does, through mitsuami's testing extension (`MIMI_ROP_testing`). An argument runs only the tests with it in their name.

For checking the look without a screen-recording permission, `SOURCEGIT_CAPTURE=<file.png>` makes the app write its main window's content to a PNG once it settles. `App.cs` lists the variables that pick what's shown first: a repository, a tab, a page, commits, a popup or a menu item.

The editor's C# bindings (`mitsuami/Interop/MimiBtvEditor.g.cs`) are generated from bemtvi's registry fragment by mitsuamia's generator, and committed. After the extension changes:

```sh
cd mitsuami
dotnet run --project ../../mitsuamia/gen/Mitsuamia.Generator -- \
    ../../bemtvi/crates/bemtvi-mitsuami-ffi/registry/mimi_btv_editor.xml \
    --namespace SourceGit.Interop --out Interop
```

`mitsuami/Interop/Editor.cs` puts them on mitsuamia's nodes, events and tasks: mitsuamia's generator writes only the raw layer for an extension it doesn't carry, and the app writes the class.

### What's checked where

The port has run on GTK since its move to mitsuami's C API: the repository's history and local changes render, and every test passes there. Its other pages and windows build and run in the tests but haven't been looked at. macOS, Windows and KDE build from the same sources but haven't been run on it yet. Windows' menu bar as a button in the title bar, set through WinUI's extension, is only type-checked. The code view draws through the GPU, which Broadway can't show, so on GTK it has been checked through its plugins and their events rather than by eye.

## Screenshots

Every capture is the same build of the port. Only the platform differs. They were taken on 2026-12-10, before the port moved to mitsuami's C API and the new mitsuamia; the views look the same, as their layouts didn't change.

* macOS (AppKit)

  | Dark | Light |
  |------|-------|
  | ![macOS dark](./screenshots/mac_dark.png) | ![macOS light](./screenshots/mac_light.png) |

* Windows (WinUI 3)

  | Dark | Light |
  |------|-------|
  | ![Windows dark](./screenshots/windows_dark.png) | ![Windows light](./screenshots/windows_light.png) |

* Linux, GNOME (GTK 4 / libadwaita)

  | Dark | Light |
  |------|-------|
  | ![GNOME dark](./screenshots/gtk_dark.png) | ![GNOME light](./screenshots/gtk_light.png) |

* Linux, KDE Plasma (Qt Quick / Kirigami)

  | Dark | Light |
  |------|-------|
  | ![KDE dark](./screenshots/kde_dark.png) | ![KDE light](./screenshots/kde_light.png) |

The rest of this README is upstream's and describes SourceGit itself. Custom themes from [sourcegit-theme](https://github.com/sourcegit-org/sourcegit-theme.git) are an Avalonia feature: the port uses the platform's appearance instead.

## Highlights

* Supports Windows/macOS/Linux
* Opensource/Free
* Fast
* Deutsch/English/Español/Bahasa Indonesia/Français/Italiano/Português/Русский/Українська/简体中文/繁體中文/日本語/தமிழ் (Tamil)/한국어
* Built-in light/dark themes
* Customize theme
* Visual commit graph
* Supports SSH access with each remote
* GIT commands with GUI
  * Clone/Fetch/Pull/Push...
  * Merge/Rebase/Reset/Revert/Cherry-pick...
  * Amend/Reword/Squash
  * Interactive rebase
  * Branches
  * Remotes
  * Tags
  * Stashes
  * Submodules
  * Worktrees
  * Archive
  * Diff
  * Save as patch/apply
  * File histories
  * Blame
  * Revision Diffs
  * Branch Diff
  * Image Diff - Side-By-Side/Swipe/Blend
* Git command logs
* Search commits
* GitFlow
* Git LFS
* Bisect
* Issue Link
* Workspace
* Custom Action
* Create PR on GitHub/Gitlab/Gitea/Gitee/Bitbucket...
* Using AI to generate commit message
* Built-in conventional commit message helper.

> [!WARNING]
> **Linux** only tested on **Debian 12** on both **X11** & **Wayland**.

## How to Use

**To use this tool, you need to install Git(>=2.25.1) first.**

You can download the latest stable from [Releases](https://github.com/sourcegit-org/sourcegit/releases/latest) or download workflow artifacts from [GitHub Actions](https://github.com/sourcegit-org/sourcegit/actions) to try this app based on latest commits.

This software creates a folder, which is platform-dependent, to store user settings, downloaded avatars and crash logs.

| OS      | PATH                                                                                             |
|---------|--------------------------------------------------------------------------------------------------|
| Windows | `%APPDATA%\SourceGit`                                                                            |
| Linux   | `${XDG_CONFIG_HOME}/SourceGit` (preference.json) `${XDG_CACHE_HOME}/SourceGit` (avatars & logs)  |
| macOS   | `~/Library/Application Support/SourceGit`                                                        |

> [!TIP]
> * You can open this data storage directory from the main menu `Open Data Storage Directory`.
> * You can create a `data` folder next to the `SourceGit` executable to force this app to store data (user settings, downloaded avatars and crash logs) into it (Portable-Mode). Only works with Windows packages and Linux AppImages.

For **Windows** users:

* **MSYS Git is NOT supported**. Please use official [Git for Windows](https://git-scm.com/download/win) instead.
* You can install the latest stable by `scoop` with follow commands:
  ```shell
  scoop bucket add extras
  scoop install sourcegit
  ```
* Pre-built binaries can be found in [Releases](https://github.com/sourcegit-org/sourcegit/releases/latest)

> [!NOTE]
> `git-flow` is no longer shipped with **Git for Windows** since `2.51.1`. You can use it by following these steps:
>  * Download [git-flow-next](https://github.com/gittower/git-flow-next/releases)
>  * Unzip & Rename the `git-flow-next` to `git-flow`
>  * Copy to `$GIT_INSTALL_DIR/cmd` or just add its path to you `PATH` directly

For **macOS** users:

* Thanks [@ybeapps](https://github.com/ybeapps) for making `SourceGit` available on `Homebrew`:
  ```shell
  brew install --cask sourcegit
  ```
* If you want to install `SourceGit.app` from GitHub Release manually, you need run following command to make sure it works:
  ```shell
  sudo xattr -cr /Applications/SourceGit.app
  ```
> [!NOTE]
> macOS packages in the `Release` page of this project are all unsigned. If you are worried about potential security issues with the above command, you can download the signed package from the [distribution repository](https://github.com/ybeapps/homebrew-sourcegit/releases) provided by [@ybeapps](https://github.com/ybeapps) (there is no need to execute the above command while installing `SourceGit`).

* Make sure [git-credential-manager](https://github.com/git-ecosystem/git-credential-manager/releases) is installed on your mac.
* You can run `echo $PATH > ~/Library/Application\ Support/SourceGit/PATH` to generate a custom PATH env file to introduce `PATH` env to SourceGit.

For **Linux** users:

* Thanks [@aikawayataro](https://github.com/aikawayataro) for providing `rpm` and `deb` repositories, hosted on [Codeberg](https://codeberg.org/yataro/-/packages).

  `deb` how to:
  ```shell
  sudo mkdir -p /etc/apt/keyrings
  curl https://codeberg.org/api/packages/yataro/debian/repository.key | sudo tee /etc/apt/keyrings/sourcegit.asc
  echo "deb [signed-by=/etc/apt/keyrings/sourcegit.asc, arch=amd64,arm64] https://codeberg.org/api/packages/yataro/debian generic main" | sudo tee /etc/apt/sources.list.d/sourcegit.list
  sudo apt update
  sudo apt install sourcegit
  ```

  `rpm` how to:
  ```shell
  curl https://codeberg.org/api/packages/yataro/rpm.repo | sed -e 's/gpgcheck=1/gpgcheck=0/' > sourcegit.repo

  # Fedora 41 and newer
  sudo dnf config-manager addrepo --from-repofile=./sourcegit.repo
  # Fedora 40 and earlier
  sudo dnf config-manager --add-repo ./sourcegit.repo

  sudo dnf install sourcegit
  ```

  If your distribution isn't using `dnf`, please refer to the documentation of your distribution on how to add an `rpm` repository.

* `AOSC OS`: In addition to AMD64 and ARM64, support for LoongArch and RISC-V has been added.
  ```shell
  sudo oma install sourcegit
  ```
  
> [!NOTE]
> RISC-V support is untested.

* `AppImage` files can be found on [AppImage hub](https://appimage.github.io/SourceGit/), `xdg-open` (`xdg-utils`) must be installed to support open native file manager.
* Make sure [git-credential-manager](https://github.com/git-ecosystem/git-credential-manager/releases) or [git-credential-libsecret](https://pkgs.org/search/?q=git-credential-libsecret) is installed on your Linux.
* Maybe you need to set environment variable `AVALONIA_SCREEN_SCALE_FACTORS`. See https://github.com/AvaloniaUI/Avalonia/wiki/Configuring-X11-per-monitor-DPI.
* If you can NOT type accented characters, such as `ê`, `ó`, try to set the environment variable `AVALONIA_IM_MODULE` to `none`.

## Commandline arguments

Users can also launcher `SourceGit` from commandline. Usage:

```
<SOURCEGIT_EXEC> <DIR>                       // Open repository in existing `SourceGit` instance or a new one
<SOURCEGIT_EXEC> --history <FILE_OR_DIR>     // Launch `SourceGit` to see the history of a file or dir
<SOURCEGIT_EXEC> --blame <FILE_PATH>         // Launch `SourceGit` to blame a file (HEAD version only) 
```

## OpenAI

This software supports using OpenAI or other AI service that has an OpenAI compatible HTTP API to generate commit message. You need configurate the service in `Preference` window.

For `OpenAI`:

* `Server` must be `https://api.openai.com/v1`

For `OrcaRouter`:

* `Server` should be `https://api.orcarouter.ai/v1`
* `API Key` should be an OrcaRouter API key (prefixed with `sk-orca-`)
* A good starting `Model` is `orcarouter/auto`, which routes each request to the best available model

For `Cheaper Inference`:

* `Server` should be `https://api.cheaperinference.com/v1`
* `API Key` should be a Cheaper Inference API key (prefixed with `ci_live_`)
* A good starting `Model` is `gpt-5.4-mini`

For `Opper`:

* `Server` should be `https://api.opper.ai/v3/compat`
* `API Key` should be an Opper API key, created at https://platform.opper.ai
* A good starting `Model` is `gpt-5.4-mini`

For `API Route`:

* `Server` should be `https://global.api-route.com/v1`
* `API Key` should be your API Route API key
* `Model` can be `gpt-6.1-sol` if it is available to your key; otherwise select an available chat model from the fetched catalog
* See the [API documentation](https://github.com/DennyHo0917/api-route/blob/main/API.md) for authentication and model discovery

For other AI service:

* The `Server` should fill in a URL equivalent to OpenAI's `https://api.openai.com/v1`. For example, when using `Ollama`, it should be `http://localhost:11434/v1` instead of `http://localhost:11434/api/generate`
* The `API Key` is optional that depends on the service

## External Tools

This app supports open repository in external tools listed in the table below.

| Tool                          | Windows | macOS | Linux |
|-------------------------------|---------|-------|-------|
| Visual Studio Code            | YES     | YES   | YES   |
| Visual Studio Code - Insiders | YES     | YES   | YES   |
| VSCodium                      | YES     | YES   | YES   |
| Cursor                        | YES     | YES   | YES   |
| Sublime Text                  | YES     | YES   | YES   |
| Zed                           | YES     | YES   | YES   |
| Visual Studio                 | YES     | NO    | NO    |

> [!NOTE]
> This app will try to find those tools based on some pre-defined or expected locations automatically. If you are using one portable version of these tools, it will not be detected by this app.  
> To solve this problem you can add a file named `external_editors.json` in app data storage directory (config dir for Linux) and provide the path directly.  
> User can also exclude some editors by using `external_editors.json`.

The format of `external_editors.json`:
```json
{
    "tools": {
        "Visual Studio Code": "D:\\VSCode\\Code.exe"
    },
    "excludes": [
        "Visual Studio Community 2019"
    ]
}
```

> [!NOTE]
> This app also supports a lot of `JetBrains` IDEs, installing `JetBrains Toolbox` will help this app to find them.

## Conventional Commit Helper

You can define your own conventional commit types (per-repository) by following steps:

1. Create a json file with your own conventional commit type definitions. For example:
```json
[
  {
    "Name": "New Feature",
    "Type": "Feature",
    "Description": "Adding a new feature",
    "PrefillShortDesc": "this is a test"
  },
  {
    "Name": "Bug Fixes",
    "Type": "Fix",
    "Description": "Fixing a bug"
  }
]
```
2. Configure the `Conventional Commit Types` in repository configuration window.  

## Contributing

Everyone is welcome to submit a PR. Please make sure your PR is based on the latest `develop` branch and the target branch of PR is `develop`.

This project has a submodule in `depends/AvaloniaEdit` which is a custom fork of [Official AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit). 
Please make sure it is initialized - enable `--recurse-submodules` option while cloning or run `git submodule update --init` after cloned.

In short, here are the commands to get started once [.NET tools are installed](https://dotnet.microsoft.com/en-us/download):

```sh
dotnet nuget add source https://api.nuget.org/v3/index.json -n nuget.org
dotnet restore
dotnet build
dotnet run --project src/SourceGit.csproj
```

Thanks to all the people who contribute.

[![Contributors](https://contrib.rocks/image?repo=sourcegit-org/sourcegit&columns=20)](https://github.com/sourcegit-org/sourcegit/graphs/contributors)

## Translation Status

You can find the current translation status in [TRANSLATION.md](https://github.com/sourcegit-org/sourcegit/blob/develop/TRANSLATION.md)

### Translate Utility Script

A script that assists with translations by reading the target language, comparing it with the base language, and going through missing keys one by one, so the translator can provide the translations interactively without needing to check each key manually.

#### Usage

Check for a given language (e.g., `pt_BR`) and optionally check for missing translations:

```bash
python translate_helper.py pt_BR [--check]
```

- `pt_BR` is the target language code (change as needed), it should correspond to a file named `pt_BR.axaml` in the `src/Resources/Locales/` directory, so you can replace it with any other language code you want to translate, e.g., `de_DE`, `es_ES`, etc.
- `--check` is an optional flag used to only check for missing keys without prompting for translations, useful for getting a list of missing translations.

The script will read the base language file (`en_US.axaml`) and the target language file (e.g., `pt_BR.axaml`), identify missing keys, and prompt you to provide translations for those keys. If the `--check` flag is used, it will only list the missing keys without prompting for translations.

## Third-Party Components

For detailed license information, see [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).
