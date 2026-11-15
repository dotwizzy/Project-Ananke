"""Private transfer kit for staged installation; no network or deployment."""
import hashlib
from pathlib import Path
import zipfile

root = Path(__file__).resolve().parents[1]
output = root / "artifacts/ananke-postinstall-kit.zip"
output.parent.mkdir(exist_ok=True)
files = {
    "LEGGIMI.txt": "docs/NEXT-STEPS.txt",
    "scripts/postinstall.sh": "scripts/postinstall.sh",
    "scripts/ananke-diagnose.py": "scripts/ananke-diagnose.py",
    "docs/POSTINSTALL.md": "docs/POSTINSTALL.md",
}
with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED) as archive:
    for name, source in files.items():
        info = zipfile.ZipInfo("ananke-postinstall-kit/" + name, (2026, 11, 10, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        info.external_attr = (0o100755 if name.endswith(".sh") else 0o100644) << 16
        archive.writestr(info, (root / source).read_bytes().replace(b"\r\n", b"\n"))
digest = hashlib.sha256(output.read_bytes()).hexdigest()
output.with_suffix(".zip.sha256").write_text(f"{digest}  {output.name}\n", encoding="ascii")
print(f"{output}\nSHA256 {digest}")
