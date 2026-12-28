<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/brand/pawcursor-horizontal-dark.png"/>
  <img src="assets/brand/pawcursor-horizontal.png" width="272" alt="PawCursor"/>
</picture>

**PawCursor · Desktop companions for Linux**

Let a calico chase your cursor, give a red fox a beret, or keep a hamster in the corner of your screen for snack breaks.

[简体中文](README.zh-CN.md) · [繁體中文](README.zh-Hant.md) · [English](README.en.md)

[Linux downloads](https://github.com/mantarimay/PawCursor-libinput/releases) · [Upstream PawCursor](https://github.com/miniongk/PawCursor) · [Issues](https://github.com/mantarimay/PawCursor-libinput/issues)

</div>

## See PawCursor in action

<div align="center">

<img src="docs/desktop-tour-en.gif" width="1240" alt="A calico waits while text is selected, then moves aside as a note scrolls."/>

<sub>In Smart mode, the calico waits for text selection to finish and finds room as the note scrolls.</sub>

</div>

Choose a companion in [Friends](docs/studio-friends-en.png) and move the pointer into the preview to play. There are 89 designs across 14 animal groups, from cats and Shibas to geckos and frogs.

| Companion | Try it |
| --- | --- |
| **[Cats & Red Panda](docs/studio-cat-en.png)** | Left- or right-click for a one-paw swat, or middle-click for both paws. |
| **[Hamsters](docs/studio-hamster-en.png)** | Choose from five species, try short or long fur and watch your hamster nibble a snack. |
| **[Ferrets and birds](docs/studio-ferret-en.png) · [Birds](docs/studio-bird-en.png)** | Watch a low scamper become an upright peek, or see a duck waddle. |
| **[Red fox](docs/studio-wear-en.png)** | Try a beret, scarf or bow tie. |
| **[Bubu and Balls](docs/studio-bubu-en.png) · [Duo](docs/studio-duo-en.png)** | See [the five-ball wave](docs/front-row.gif), or let the Siamese kitten chase Bubu. |

[13 cats and a red panda](docs/coats.png) · [Ferrets, weasels and birds](docs/friends.png) · [New companions in motion](docs/new-friends.gif)

## Wayland architecture and support

PawCursor combines **gtk-layer-shell** for transparent desktop overlays with a
**libinput global pointer backend** for pointer motion, buttons and touchpad
scrolling. Touchpad tap-to-click is enabled on supported devices: one-finger
tap is primary click, two-finger tap is secondary click, and three-finger tap
is middle click. Vertical and horizontal scrolling are supported as well.

This design targets independent Wayland compositors including **Niri, Sway,
Hyprland, River, Wayfire, labwc and KDE Plasma**. The overlay depends on the
compositor's Layer Shell support; global input access depends on the active
session's device permissions. If libinput reports access denied, check that
PawCursor is running in your logged-in graphical session. Some distributions
may require granting the account membership in the `input` group; that group
provides broad access to input devices, so use it only if the session ACLs do
not provide access and you accept that permission.

## Install runtime dependencies

Package names for the GTK 3 Layer Shell module and libinput runtime by
distribution:

| Distribution | Install command |
| --- | --- |
| Arch Linux | `sudo pacman -S gtk3 gtk-layer-shell libinput` |
| Fedora | `sudo dnf install gtk3 gtk-layer-shell libinput` |
| Debian / Ubuntu | `sudo apt install libgtk-3-0 libgtk-layer-shell0 libinput10` |
| openSUSE | `sudo zypper install gtk3 libgtk-layer-shell0 libinput-1_0-0` |
| NixOS | `nix shell nixpkgs#gtk3 nixpkgs#gtk-layer-shell nixpkgs#libinput` |

`gtk-layer-shell` provides native transparent overlays where supported;
`libinput` provides independent Wayland pointer and touchpad input. PawCursor
also uses GTK 3, X11/XCB libraries, json-c and PulseAudio-compatible audio.
The DEB and RPM packages declare their standard runtime dependencies; install
the Layer Shell and libinput packages above separately if the package manager
does not install them as recommendations.

## Download and install

Choose the package for your CPU architecture: `x86_64` uses x64 / `amd64`, and
`aarch64` uses ARM64. Download current files from
[GitHub Releases](https://github.com/mantarimay/PawCursor-libinput/releases).

### Debian and Ubuntu (`.deb`)

Download the matching `pawcursor_VERSION_amd64.deb` or
`pawcursor_VERSION_arm64.deb`, then install it with APT so dependencies can
be resolved:

```sh
sudo apt install ./pawcursor_2.4.1_amd64.deb
```

### Fedora and openSUSE (`.rpm`)

Download the matching x86_64 or aarch64 RPM. Use DNF on Fedora:

```sh
sudo dnf install ./pawcursor-2.4.1-1.x86_64.rpm
```

Use zypper on openSUSE:

```sh
sudo zypper install ./pawcursor-2.4.1-1.x86_64.rpm
```

### Portable tarball (all distributions)

Download the x64 or ARM64 `.tar.gz`, extract the complete folder and keep its
files together. From the extracted directory:

```sh
tar -xzf PawCursor-2.4.1-Linux-x64.tar.gz
cd PawCursor-2.4.1-Linux-x64
./PawCursor
```

The portable build includes the .NET runtime, animation engine and media, but
still needs the native GTK 3, X11/XCB, json-c and PulseAudio-compatible runtime
libraries listed above. On NixOS, use a configured FHS environment or
`nix-ld` for prebuilt Linux binaries in addition to making the libraries
available.

## Start PawCursor

Open the Studio with `pawcursor --studio`, choose a companion, then select
**Use on desktop**. Start `pawcursor` again to reopen Studio. Use
`pawcursor --desktop` to start the selected companion directly; add it to
your compositor's startup configuration if desired.

```sh
pawcursor --studio
pawcursor --desktop
pawcursor --status
```

X11 supports desktop-wide tracking, clicks and scroll reactions. On Wayland,
native overlays use gtk-layer-shell on compatible compositors. The global
libinput backend supplies pointer motion and button/scroll events when device
access is available. If an overlay cannot be used, choose the interactive
companion window in Settings.

## Build from source

With the required .NET SDK, Rust, Python and native development libraries
installed, run from the repository root:

```sh
bash linux/build.sh
```

Portable tarballs, DEB and RPM packages are written to `linux/bin/packages`.
See [the Linux packaging guide](linux/README.md) for additional build and
desktop integration notes.

## Credits and license

Based on [PawCursor by miniongk](https://github.com/miniongk/PawCursor). This
fork adds the independent Wayland `libinput` backend. Program code is
provided under the
[MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). Character artwork and other
excluded materials are covered separately; see [NOTICE.txt](NOTICE.txt).
