"""Windows regression check. Build both resource modes in a temporary directory."""

import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[2]
CSC = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"


def probe(exe, *args):
    run = subprocess.run([exe, *args], cwd=ROOT, capture_output=True, timeout=120)
    if run.returncode:
        raise RuntimeError(run.stderr.decode(errors="replace"))
    return run.stdout.splitlines()


def check(out):
    index = out / "MediaIndex.g.cs"
    subprocess.run([sys.executable, ROOT / "tools/media/pack.py", "--out", out,
                    "--index", index], check=True)
    patterns = ("assets/cat*.png", "assets/Parts.bin", "assets/Shelf.png",
                "sounds/*.wav", "tools/animals/sounds/pal-*.wav")
    originals = sorted(path.relative_to(ROOT) for pattern in patterns for path in ROOT.glob(pattern))
    if len(originals) != 60:
        raise RuntimeError("The v2.3 reference must contain exactly 60 media files")
    common = [CSC, "/nologo", "/langversion:5", "/unsafe", "/codepage:65001", "/optimize+",
              "/platform:x64", "/define:PAW_ANIMALS", "/target:exe", "/main:MediaChecks"]
    sources = [Path("src/*.cs"), Path("src/Pocket/*.cs"), Path("tools/animals/*.cs"),
               Path("tools/animals/generated/AnimalBook.g.cs"), Path("tools/media/MediaChecks.cs")]
    baseline = out / "Embedded.exe"
    split = out / "Split.exe"
    resources = [f"/resource:{path},{path.name}" for path in originals]
    subprocess.run(common + [f"/out:{baseline}"] + resources + sources, cwd=ROOT, check=True)
    subprocess.run(common + [f"/out:{split}", "/define:PAW_SPLIT", index] + sources,
                   cwd=ROOT, check=True)

    expected = probe(baseline, *originals)
    actual = probe(split, *originals)
    if len(actual) != len(expected):
        raise RuntimeError("Mismatched number of checks")
    for before, after in zip(expected, actual):
        if before != after:
            raise RuntimeError(f"Media mismatch {before!r} vs {after!r}")
    print(f"PASS {len(actual)} identical media, image and PCM hashes")

    content = out / "Content"
    packs = sorted(content.glob("*.pawbase"))
    if len(packs) != 4:
        raise RuntimeError("Expected four base packs")
    for path in packs:
        raw = path.read_bytes()
        path.unlink()
        probe(split, "--fault", path.name, path.name)
        for invalid in (raw[:-1], raw + b"X"):
            path.write_bytes(invalid)
            probe(split, "--fault", path.name, "Wrong pack length")
        for pos in (0, -1):
            bad = bytearray(raw)
            bad[pos] ^= 1
            path.write_bytes(bad)
            probe(split, "--fault", path.name, "SHA-256")
        path.write_bytes(raw)
        print(f"PASS {path.name} missing, truncated, extended, first and last byte corrupted")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="paw-media-") as folder:
        check(Path(folder))
