"""Regenerate or check the Windows Rust notices without downloads (Python 3.11+).

After a release build, run from the repository root:
    python tools/runtime/licenses/generate.py --target-dir bin/runtime/obj/rust
Add --check for a read-only comparison. Requires the build's Cargo registry
cache, release dep-info, rustc metadata and installed standard library notices.
"""

import argparse
from hashlib import sha256
from html import unescape
import json
import os
from pathlib import Path
import re
import tarfile
import tomllib


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
OUT = HERE / "Rust-THIRD-PARTY.txt"
TARGET = "x86_64-pc-windows-msvc"
REGISTRY = Path(os.environ.get("CARGO_HOME", Path.home() / ".cargo")) / "registry"
BUILD = {"proc-macro2", "quote", "serde_derive", "syn", "unicode-ident"}
RUNTIME = {"itoa", "memchr", "serde", "serde_core", "serde_json", "zmij"}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def dependencies(target):
    locked = {}
    for folder in ("packs", "raster"):
        lock = ROOT / "runtime" / folder / "Cargo.lock"
        for package in tomllib.loads(lock.read_text(encoding="utf-8"))["package"]:
            name = package["name"]
            if "source" not in package:
                require(name in {"paw-packs", "paw_raster"}, f"Review local dependency {name}")
                continue
            require(package["source"] == "registry+https://github.com/rust-lang/crates.io-index",
                    f"Review registry for {name}")
            require(locked.setdefault(name, package) == package, f"Multiple versions of {name}")
    require(locked.keys() == BUILD | RUNTIME, "Review runtime and code-generation dependencies")
    dep_info = "\n".join(p.read_text(encoding="utf-8") for p in
                         (target / "release/deps").glob("*.d")).replace("\\", "/")
    compiled = set(re.findall(r"/registry/src/[^/]+/([^/]+)/src/", dep_info))
    expected = {f"{key}-{p['version']}" for key, p in locked.items()}
    require(compiled == expected, f"Build and lockfiles differ: {compiled ^ expected}")
    return locked


def package_files(package):
    """Verify the original archive and the extracted copies of all quoted files."""
    name = package["name"]
    key = f"{name}-{package['version']}"
    archive = next((REGISTRY / "cache").glob(f"*/{key}.crate"))
    require(sha256(archive.read_bytes()).hexdigest() == package["checksum"], f"Bad archive {key}")
    directory = REGISTRY / "src" / archive.parent.name / key
    with tarfile.open(archive, "r:gz") as tar:
        def read(filename):
            data = (directory / filename).read_bytes()
            require(tar.extractfile(f"{key}/{filename}").read() == data,
                    f"Extracted copy differs for {key}/{filename}")
            return data.decode("utf-8").replace("\r\n", "\n").strip("\n")

        meta = tomllib.loads(read("Cargo.toml"))["package"]
        require(meta["name"] == name and meta["version"] == package["version"], key)
        require(meta["license"] in {"MIT", "MIT OR Apache-2.0", "Unlicense OR MIT",
                                    "(MIT OR Apache-2.0) AND Unicode-3.0"},
                f"Review license for {key}")
        files = {"LICENSE-MIT": read("LICENSE-MIT")}
        if "Unicode-3.0" in meta["license"]:
            files["LICENSE-UNICODE"] = read("LICENSE-UNICODE")
        if name == "memchr":
            files["COPYING"] = read("COPYING")
        if name == "serde_json":
            note = read("src/lexical/mod.rs").split("//!")[0]
            require("copyright Alexander Huszagh." in note, "Check lexical attribution")
            files["src/lexical/mod.rs"] = note[note.index("// Dual licensed"):].strip()
        if name == "zmij":
            url = re.search(r"\[upstream\]: (https://github.com/vitaut/zmij/tree/\w+)",
                            read("README.md"))[1]
            files["README.md (upstream credit)"] = "C++ implementation by Victor Zverovich\n" + url
    return meta, files


def rust_library(target, lines, terms):
    outputs = json.loads((target / ".rustc_info.json").read_text(encoding="utf-8"))["outputs"]
    values = [item["stdout"] for item in outputs.values() if item["success"]]
    version = next(value for value in values if value.startswith("rustc "))
    require(f"host: {TARGET}" in version, "Review notices for this target")
    sysroot = next(Path(s) for v in values for s in v.splitlines()
                   if Path(s).is_absolute() and (Path(s)/"share/doc/rust").is_dir())
    manifest = sysroot / "lib/rustlib/multirust-channel-manifest.toml"
    if manifest.exists():
        installed = tomllib.loads(manifest.read_text(encoding="utf-8"))["pkg"]
        require("rustc " + installed["rust-std"]["version"] == version.splitlines()[0],
                "Installed Rust standard library differs from this build")
    doc = sysroot / "share/doc/rust"
    report = (doc / "COPYRIGHT-library.html").read_text(encoding="utf-8")
    sources = report.split('<h2 id="out-of-tree-dependencies">')[0]
    lines.extend(["", "3. Rust standard library", "------------------------",
                  version.splitlines()[0], TARGET,
                  "Source    Rust distribution, share/doc/rust/COPYRIGHT-library.html",
                  "          and share/doc/rust/licenses/",
                  "The Rust Standard Library is dual-licensed under Apache 2.0 and MIT terms.",
                  "We use the MIT option where available. Unicode data has separate terms.",
                  "Copyrights in the Rust Standard Library are retained by their contributors.",
                  "See https://thanks.rust-lang.org for authorship information.", ""])
    # Use the actual copyright from the library report in the MIT template.
    owner = re.search(r"<b>Copyright:</b> ([^<]+)</p>", sources)[1]
    for filename in (".", "library/backtrace", "library/std/src/sync/mpmc",
                     "library/core/src/unicode/unicode_data.rs"):
        block = sources.split(f"<code>{filename}</code>", 1)[1].split("</div>", 1)[0]
        rights = re.findall(r"<b>Copyright:</b> ([^<]+)</p>", block.split("<b>Exceptions:")[0])
        lines.append("Rust library root" if filename == "." else filename)
        lines.extend("  Copyright " + unescape(text) for text in rights)
    for license_id in ("MIT", "Unicode-3.0"):
        text = (doc / f"licenses/{license_id}.txt").read_text(encoding="utf-8").strip("\n")
        terms.setdefault(text.replace("<year> <copyright holders>", owner), []).append(
            f"Rust standard library / licenses/{license_id}.txt")

    # Include the installed target's library crates plus associated build and
    # Windows support notices, without listing unrelated OS-specific backends.
    rlibs = {p.stem[3:].rsplit("-", 1)[0] for p in
             (sysroot / "lib/rustlib" / TARGET / "lib").glob("lib*.rlib")}
    require({"std", "cfg_if", "hashbrown", "windows_link"} <= rlibs, "Unexpected library set")
    extra = {"cc", "foldhash", "windows-sys", "windows-targets", "windows_x86_64_msvc"}
    lines.extend(["", "Selected library and build support notices for Windows x64",
                  "This list includes toolchain components that may be removed at link time."])
    for section in re.split(r"<h3>[^ ]+ ", report)[1:]:
        key = section.split("</h3>")[0]
        name = key.rsplit("-", 1)[0]
        if name not in extra and name.replace("-", "_") not in rlibs:
            continue
        declared = re.search(r"<b>License:</b> (.+?)</p>", section)[1]
        license_id = "MIT" if "MIT" in declared else declared
        require(license_id in {"MIT", "Zlib"}, f"Review Rust component {key}")
        lines.append(f"  {key}    {license_id}")
        notices = re.findall(r"<summary><code>(.*?)</code></summary>\s*<pre>(.*?)</pre>",
                             section, re.DOTALL)
        chosen = [(a, b) for a, b in notices if "apache" not in a.lower()]
        require(chosen, f"Missing Rust notice for {key}")
        for filename, notice in chosen:
            text = unescape(notice).lstrip("\n").rstrip()
            terms.setdefault(text, []).append(f"Rust / {key} / {filename}")


def generate(target):
    locked = dependencies(target)
    lines = ["PawCursor | Rust third-party notices for Windows x64",
             "====================================================",
             "", "These notices cover third-party components used to build paw_packs.dll",
             "and paw_raster.dll. PawCursor's own code and assets are described in the",
             "accompanying LICENSE and NOTICE.txt. Third-party terms are preserved below.",
             "", "Sources    runtime/packs/Cargo.lock and runtime/raster/Cargo.lock",
             "           Cargo registry archives checked against their locked SHA-256 hashes",
             "           Rust toolchain and standard library notices identified in section 3",
             "", "Only paw_packs.dll has third-party Cargo dependencies in this build.",
             "Where a choice is available, the MIT option is used. The generated tables",
             "in unicode-ident also carry the Unicode License v3."]
    terms = {}
    for heading, group in [("1. Cargo library dependencies", RUNTIME),
                           ("2. Code generation and procedural macros", BUILD)]:
        lines.extend(["", heading, "-" * len(heading)])
        for name in sorted(group):
            package = locked[name]
            meta, files = package_files(package)
            key = f"{name} {package['version']}"
            lines.extend(["", key, "  Authors     " + ", ".join(meta["authors"]),
                          "  Declared    " + meta["license"],
                          f"  Source      https://crates.io/crates/{name}/{package['version']}"])
            for filename, text in files.items():
                terms.setdefault(text, []).append(f"{key} / {filename}")
    rust_library(target, lines, terms)
    lines.extend(["", "4. License texts and notices", "----------------------------",
                  "Identical texts are printed once with all corresponding sources."])
    for text, references in terms.items():
        lines.extend(["", "=" * 72, *references, "-" * 72, text])
    return ("\n".join(lines) + "\n").encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target-dir", type=Path, required=True, help="Cargo target directory")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    result = generate(args.target_dir)
    if args.check:
        require(OUT.read_bytes().replace(b"\r\n", b"\n") == result,
                f"Update {OUT.name} for this build")
    else:
        OUT.write_bytes(result)
    print(f"{OUT.name}  {len(result)} bytes  SHA-256 {sha256(result).hexdigest()}")
