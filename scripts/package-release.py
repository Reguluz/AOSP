#!/usr/bin/env python3
"""Build and package AOSP release archives for Windows, macOS, and Linux."""

from __future__ import annotations

import argparse
import hashlib
import io
import mmap
import os
import re
import shutil
import stat
import struct
import subprocess
import sys
import tarfile
import tempfile
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PROPS_PATH = ROOT / "Directory.Build.props"
ICO_PATH = ROOT / "src" / "Aosp" / "Assets" / "Aosp.ico"
WPF_PROJECT = ROOT / "src" / "Aosp" / "Aosp.csproj"
DESKTOP_PROJECT = ROOT / "src" / "Aosp.Desktop" / "Aosp.Desktop.csproj"
SUBSCRIPTIONS_PATH = ROOT / "src" / "Aosp.Core" / "subscriptions.json"

ALL_TARGETS = ("win-x64", "win10-x64", "macos-arm64", "macos-x64", "linux-x64", "linux-arm64")

ICNS_TYPES = {
    16: [b"icp4"],
    32: [b"icp5"],
    64: [b"icp6", b"ic11"],
    128: [b"ic07", b"ic12"],
    256: [b"ic08", b"ic13"],
}


def read_version() -> str:
    tree = ET.parse(PROPS_PATH)
    node = tree.find(".//Version")
    if node is None or not (node.text and node.text.strip()):
        raise RuntimeError(f"Could not find <Version> in {PROPS_PATH}")
    return node.text.strip()


def extract_ico_pngs(ico_path: Path) -> dict[int, bytes]:
    data = ico_path.read_bytes()
    _, _, count = struct.unpack_from("<HHH", data, 0)
    frames: dict[int, bytes] = {}
    for index in range(count):
        width, height, _, _, _, _, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + index * 16)
        size_px = width or 256
        if (height or 256) != size_px:
            continue
        blob = data[offset : offset + size]
        if blob.startswith(b"\x89PNG"):
            frames[size_px] = blob
    if 256 not in frames:
        raise RuntimeError(f"256x256 PNG frame not found in {ico_path}")
    return frames


def build_icns(frames: dict[int, bytes]) -> bytes:
    chunks = bytearray()
    for size_px, types in sorted(ICNS_TYPES.items()):
        png = frames.get(size_px)
        if not png:
            continue
        for ostype in types:
            chunks += ostype + struct.pack(">I", 8 + len(png)) + png
    return b"icns" + struct.pack(">I", 8 + len(chunks)) + bytes(chunks)


def build_info_plist(version: str) -> str:
    return f"""<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>AOSP</string>
    <key>CFBundleExecutable</key>
    <string>AOSP</string>
    <key>CFBundleIconFile</key>
    <string>AOSP.icns</string>
    <key>CFBundleIdentifier</key>
    <string>io.github.reguluz.aosp</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>AOSP</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>{version}</string>
    <key>CFBundleVersion</key>
    <string>{version}</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.music</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSPrincipalClass</key>
    <string>NSApplication</string>
</dict>
</plist>
"""


def build_desktop_entry() -> str:
    return """[Desktop Entry]
Type=Application
Version=1.0
Name=AOSP
GenericName=Audio Plugin Manager
Comment=Alliance of Open-source Sound Plugins manager
# Update Exec and Icon to absolute paths if installing to ~/.local/share/applications/
Exec=AOSP
Icon=AOSP
Terminal=false
Categories=AudioVideo;Audio;Music;
"""


def run(cmd: list[str]) -> None:
    print("+", " ".join(cmd), flush=True)
    subprocess.run(cmd, cwd=ROOT, check=True)


def add_unix_zip_dir(zf: zipfile.ZipFile, arcname: str) -> None:
    name = arcname.rstrip("/") + "/"
    info = zipfile.ZipInfo(name)
    info.create_system = 3  # Unix
    info.external_attr = (stat.S_IFDIR | 0o755) << 16 | 0x10
    zf.writestr(info, b"")


def add_unix_zip_file(zf: zipfile.ZipFile, src: Path, arcname: str, mode: int) -> None:
    info = zipfile.ZipInfo(arcname)
    info.create_system = 3  # Unix
    info.compress_type = zipfile.ZIP_DEFLATED
    info.external_attr = (stat.S_IFREG | mode) << 16
    zf.writestr(info, src.read_bytes())


def windows_cet_enabled(exe: Path) -> bool:
    """Check the final x64 host, including any SDK changes made during bundling."""
    with exe.open("rb") as f, mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ) as image:
        pe, = struct.unpack_from("<I", image, 0x3C)
        machine, sections = struct.unpack_from("<HH", image, pe + 4)
        if machine != 0x8664:
            raise RuntimeError(f"Expected x64 host: {exe}")
        optional_size, = struct.unpack_from("<H", image, pe + 20)
        optional = pe + 24
        # PE32+ data directory 6 is IMAGE_DIRECTORY_ENTRY_DEBUG.
        debug, size = struct.unpack_from("<II", image, optional + 112 + 6 * 8)
        for index in range(sections):
            section = optional + optional_size + index * 40
            length, rva, _, raw = struct.unpack_from("<IIII", image, section + 8)
            if rva <= debug < rva + length:
                for offset in range(0, size, 28):
                    entry = raw + debug - rva + offset
                    kind, count, _, pointer = struct.unpack_from("<IIII", image, entry + 12)
                    if kind == 20 and count:  # IMAGE_DEBUG_TYPE_EX_DLLCHARACTERISTICS
                        return bool(image[pointer] & 1)  # CET_COMPAT
    raise RuntimeError(f"Missing CET metadata in {exe}")


def package_windows(target: str, version: str, staging_root: Path, output_dir: Path) -> Path:
    publish_dir = staging_root / target
    if publish_dir.exists():
        shutil.rmtree(publish_dir)
    run([
        "dotnet", "publish", str(WPF_PROJECT),
        "-c", "Release",
        f"-p:Version={version}",
        "-r", "win-x64",
        "--artifacts-path", str(staging_root / (target + "-build")),
        f"-p:AospWin10Compat={str(target == 'win10-x64').lower()}",
        "--self-contained", "true",
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true",
        "-p:PublishTrimmed=false",
        "-p:DebugType=none",
        "-p:CopyOutputSymbolsToPublishDirectory=false",
        "-o", str(publish_dir),
    ])
    exe = publish_dir / "AOSP.exe"
    subs = publish_dir / "subscriptions.json"
    if not subs.exists():
        shutil.copy2(SUBSCRIPTIONS_PATH, subs)
    if not exe.exists():
        raise RuntimeError(f"Expected {exe} not found")

    if windows_cet_enabled(exe) != (target == "win-x64"):
        raise RuntimeError(f"Incorrect CET flag for {target}")

    archive = output_dir / f"AOSP-v{version}-{target}.zip"
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        zf.write(exe, "AOSP.exe")
        zf.write(subs, "subscriptions.json")
    return archive


def create_macos_installer(bundle: Path, image: Path, arch: str) -> None:
    # Only the native macOS release job needs dmgbuild. Keep cross-publishing ZIPs portable.
    import dmgbuild

    dmgbuild.build_dmg(str(image), "AOSP", settings={
        "format": "UDZO",
        "files": [str(bundle)],
        "symlinks": {"Applications": "/Applications"},
        "background": "builtin-arrow",
        "window_rect": ((120, 120), (640, 240)),
        "icon_locations": {"AOSP.app": (144, 116), "Applications": (496, 116)},
        "icon_size": 112,
        "text_size": 14,
        "hide_extensions": ["AOSP.app"],
        "icon": str(bundle / "Contents/Resources/AOSP.icns"),
    })

    # Validate the actual disk image before adding it to the release checksums.
    run(["hdiutil", "verify", str(image)])
    with tempfile.TemporaryDirectory() as mount:
        run(["hdiutil", "attach", "-readonly", "-nobrowse", "-mountpoint", mount, str(image)])
        try:
            root = Path(mount)
            app = root / "AOSP.app"
            binary = app / "Contents/MacOS/AOSP"
            if not binary.is_file() or not os.access(binary, os.X_OK):
                raise RuntimeError(f"Missing executable in {image.name}")
            if (root / "Applications").readlink() != Path("/Applications"):
                raise RuntimeError(f"Incorrect Applications shortcut in {image.name}")
            if not (root / ".DS_Store").is_file() or not (root / ".background.tiff").is_file():
                raise RuntimeError(f"Missing Finder layout in {image.name}")
            run(["lipo", str(binary), "-verify_arch", arch])
            run(["codesign", "--verify", "--deep", "--strict", str(app)])
        finally:
            run(["hdiutil", "detach", mount])


def package_macos(target: str, rid: str, version: str, icns_bytes: bytes, staging_root: Path, output_dir: Path) -> list[Path]:
    publish_dir = staging_root / f"{target}-publish"
    bundle_dir = staging_root / target / "AOSP.app"
    for path in (publish_dir, staging_root / target):
        if path.exists():
            shutil.rmtree(path)

    run([
        "dotnet", "publish", str(DESKTOP_PROJECT),
        "-c", "Release",
        f"-p:Version={version}",
        "-r", rid,
        "--self-contained", "true",
        # Keep managed assemblies inside the signed host. Only native Mach-O
        # dependencies belong next to the executable under Contents/MacOS.
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=false",
        "-p:PublishTrimmed=false",
        "-p:DebugType=none",
        "-p:CopyOutputSymbolsToPublishDirectory=false",
        "-o", str(publish_dir),
    ])

    contents_dir = bundle_dir / "Contents"
    macos_dir = contents_dir / "MacOS"
    resources_dir = contents_dir / "Resources"
    macos_dir.mkdir(parents=True, exist_ok=True)
    resources_dir.mkdir(parents=True, exist_ok=True)

    (contents_dir / "Info.plist").write_text(build_info_plist(version), encoding="utf-8", newline="\n")
    (contents_dir / "PkgInfo").write_bytes(b"APPL????")
    (resources_dir / "AOSP.icns").write_bytes(icns_bytes)

    for item in sorted(publish_dir.rglob("*")):
        rel = item.relative_to(publish_dir)
        if item.suffix.lower() in {".pdb", ".dbg"}:
            continue
        dest = macos_dir / rel
        if item.is_dir():
            dest.mkdir(parents=True, exist_ok=True)
        else:
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(item, dest)

    app_binary = macos_dir / "AOSP"
    if not app_binary.exists():
        raise RuntimeError(f"Expected {app_binary} not found")

    if sys.platform == "darwin":
        for candidate in macos_dir.rglob("*"):
            if candidate.is_file() and (candidate.name in {"AOSP", "createdump"} or candidate.suffix == ".dylib"):
                candidate.chmod(0o755)
        run(["codesign", "--force", "--deep", "--sign", "-", str(bundle_dir)])
        run(["codesign", "--verify", "--deep", "--strict", str(bundle_dir)])
    elif signer := shutil.which("rcodesign"):
        # Cross-builds can produce ad-hoc signed bundles without an Apple identity.
        run([signer, "sign", str(bundle_dir)])
        if not (contents_dir / "_CodeSignature" / "CodeResources").is_file():
            raise RuntimeError("Missing signed macOS resource manifest")
    else:
        print("Warning: macOS bundle is unsigned. Install rcodesign or build on macOS.", file=sys.stderr)

    archive = output_dir / f"AOSP-v{version}-{target}.zip"
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        added_dirs: set[str] = set()
        for root_dir in [bundle_dir, *sorted(p for p in bundle_dir.rglob("*") if p.is_dir())]:
            arc_dir = root_dir.relative_to(bundle_dir.parent).as_posix()
            if arc_dir not in added_dirs:
                add_unix_zip_dir(zf, arc_dir)
                added_dirs.add(arc_dir)
        for file_path in sorted(p for p in bundle_dir.rglob("*") if p.is_file()):
            arc_name = file_path.relative_to(bundle_dir.parent).as_posix()
            is_exec = file_path.name in {"AOSP", "createdump"} or file_path.suffix == ".dylib"
            add_unix_zip_file(zf, file_path, arc_name, 0o755 if is_exec else 0o644)
    # Existing clients download the ZIP for verified in-app updates.
    if sys.platform != "darwin":
        return [archive]
    image = archive.with_suffix(".dmg")
    create_macos_installer(bundle_dir, image, "arm64" if rid == "osx-arm64" else "x86_64")
    return [archive, image]


def package_linux(target: str, rid: str, version: str, png_bytes: bytes, staging_root: Path, output_dir: Path) -> Path:
    publish_dir = staging_root / target
    if publish_dir.exists():
        shutil.rmtree(publish_dir)

    run([
        "dotnet", "publish", str(DESKTOP_PROJECT),
        "-c", "Release",
        f"-p:Version={version}",
        "-r", rid,
        "--self-contained", "true",
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true",
        "-p:PublishTrimmed=false",
        "-p:DebugType=none",
        "-p:CopyOutputSymbolsToPublishDirectory=false",
        "-o", str(publish_dir),
    ])

    binary = publish_dir / "AOSP"
    if not binary.exists():
        raise RuntimeError(f"Expected {binary} not found")

    folder = f"AOSP-v{version}-{target}"
    archive = output_dir / f"{folder}.tar.gz"

    def add_tar_dir(tf: tarfile.TarFile, name: str) -> None:
        info = tarfile.TarInfo(name=name)
        info.type = tarfile.DIRTYPE
        info.mode = 0o755
        info.uid = 0
        info.gid = 0
        info.uname = ""
        info.gname = ""
        tf.addfile(info)

    def add_tar_bytes(tf: tarfile.TarFile, name: str, payload: bytes, mode: int) -> None:
        info = tarfile.TarInfo(name=name)
        info.size = len(payload)
        info.mode = mode
        info.uid = 0
        info.gid = 0
        info.uname = ""
        info.gname = ""
        tf.addfile(info, io.BytesIO(payload))

    with tarfile.open(archive, "w:gz", compresslevel=9) as tf:
        add_tar_dir(tf, folder)
        add_tar_bytes(tf, f"{folder}/AOSP", binary.read_bytes(), 0o755)
        add_tar_bytes(tf, f"{folder}/AOSP.png", png_bytes, 0o644)
        add_tar_bytes(tf, f"{folder}/AOSP.desktop", build_desktop_entry().encode("utf-8"), 0o644)
    return archive


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def write_checksums(output_dir: Path, archives: list[Path]) -> Path:
    checksums = output_dir / "SHA256SUMS.txt"
    existing: dict[str, str] = {}
    if checksums.exists():
        for line in checksums.read_text(encoding="utf-8").splitlines():
            parts = line.strip().split(None, 1)
            if len(parts) == 2:
                digest, name = parts[0], parts[1].lstrip("*")
                if (output_dir / name).exists():
                    existing[name] = digest
    for archive in archives:
        existing[archive.name] = sha256_file(archive)
    lines = [f"{existing[name]}  {name}" for name in sorted(existing)]
    checksums.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    return checksums


def main() -> int:
    parser = argparse.ArgumentParser(description="Build AOSP release packages for all platforms.")
    parser.add_argument("--version", help="Override version from Directory.Build.props")
    parser.add_argument("--output", type=Path, help="Output directory (default: .artifacts/release-<version>)")
    parser.add_argument(
        "--targets",
        nargs="+",
        choices=[*ALL_TARGETS, "all"],
        default=["all"],
        help="Target platforms to package",
    )
    parser.add_argument("--keep-staging", action="store_true", help="Keep intermediate publish directories")
    args = parser.parse_args()

    version = (args.version or read_version()).lstrip("vV")
    if not re.fullmatch(r"[0-9]+(?:[.][0-9]+){1,3}(?:-[0-9A-Za-z.-]+)?(?:[+][0-9A-Za-z.-]+)?", version):
        parser.error("Expected a numeric version with optional prerelease and build metadata")
    targets = list(ALL_TARGETS) if "all" in args.targets else args.targets
    output_dir = (args.output or (ROOT / ".artifacts" / f"release-{version}")).resolve()
    staging_root = output_dir / "_staging"
    output_dir.mkdir(parents=True, exist_ok=True)
    staging_root.mkdir(parents=True, exist_ok=True)

    frames = extract_ico_pngs(ICO_PATH)
    icns_bytes = build_icns(frames)
    png_bytes = frames[256]

    produced: list[Path] = []
    try:
        for target in targets:
            if target in ("win-x64", "win10-x64"):
                produced.append(package_windows(target, version, staging_root, output_dir))
            elif target == "macos-arm64":
                produced.extend(package_macos(target, "osx-arm64", version, icns_bytes, staging_root, output_dir))
            elif target == "macos-x64":
                produced.extend(package_macos(target, "osx-x64", version, icns_bytes, staging_root, output_dir))
            elif target == "linux-x64":
                produced.append(package_linux(target, "linux-x64", version, png_bytes, staging_root, output_dir))
            elif target == "linux-arm64":
                produced.append(package_linux(target, "linux-arm64", version, png_bytes, staging_root, output_dir))
    finally:
        if not args.keep_staging and staging_root.exists():
            shutil.rmtree(staging_root, ignore_errors=True)

    checksums = write_checksums(output_dir, produced)
    print("\nPackaged release artifacts:")
    for path in produced:
        print(f"  {path.name:36s} {path.stat().st_size / (1024 * 1024):6.2f} MB")
    print(f"  {checksums.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
