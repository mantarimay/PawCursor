# PawCursor for independent Wayland compositors

PawCursor brings animated desktop companions to Linux. This fork adds a
`libinput`-based global pointer backend for Wayland compositors that do not
provide a desktop-specific cursor-position protocol.

[简体中文](README.zh-CN.md) · [繁體中文](README.zh-Hant.md) · [Upstream PawCursor](https://github.com/miniongk/PawCursor)

## Wayland input support

The custom backend reads pointer events through `libinput`, independently of
the compositor. It supports global cursor tracking, touchpad taps (`BTN_TOUCH`),
right- and middle-clicks, dragging, and two-finger scrolling. This makes
desktop-wide interactions available on independent compositors such as
**Niri, Sway, River, and Hyprland**.

The backend needs permission to read input devices. Add your user to the
`input` group, then fully log out and back in for the new group membership to
take effect:

```sh
sudo usermod -aG input $USER
```

Membership in `input` grants access to input devices; only add accounts that
should have that access.

For native Wayland overlays, install the `gtk-layer-shell` runtime as well as
`libinput`. On openSUSE, for example:

```sh
sudo zypper install libinput-1_0-0 libgtk-layer-shell0
```

Package names can differ across distributions. `libinput` provides the input
backend, while `gtk-layer-shell` enables the transparent desktop overlay where
the compositor supports Layer Shell.

## Install on openSUSE

Download the RPM for your architecture from the
[GitHub releases](https://github.com/mantarimay/PawCursor-libinput/releases),
then install it with zypper. For x86_64:

```sh
sudo zypper install ./pawcursor-2.4.1-1.x86_64.rpm
```

Use the matching `.aarch64.rpm` for ARM64. Zypper resolves the package's
declared runtime dependencies. After installation, complete the `input` group
setup above and re-login before starting PawCursor.

## Start PawCursor in Niri

Add this to your Niri configuration to start the selected companion when you
log in:

```kdl
spawn-at-startup "pawcursor" "--desktop"
```

The `--desktop` option starts the companion directly. Run `pawcursor --studio`
to open the Studio window.

## Build from source

From the repository root, run:

```sh
bash linux/build.sh
```

The build produces portable, DEB, and RPM packages under
`linux/bin/packages`. See [the Linux guide](linux/README.md) for additional
platform notes and commands.

## Credits and license

This project is based on [PawCursor by miniongk](https://github.com/miniongk/PawCursor).
The upstream project inspired the desktop companions, Studio, and much of the
Linux application. This fork adds the independent Wayland `libinput` backend.

The code is provided under the
[MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). Character artwork and other
excluded materials are covered separately; see [NOTICE.txt](NOTICE.txt).
