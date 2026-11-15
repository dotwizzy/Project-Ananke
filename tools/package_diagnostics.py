"""Create a standalone local diagnostic kit, with no external dependencies."""
import hashlib
from pathlib import Path
import zipfile

root = Path(__file__).resolve().parents[1]
destination = root / "artifacts/ananke-diagnostic-kit.zip"
destination.parent.mkdir(exist_ok=True)
files = {
    "ananke-diagnose.py": "scripts/ananke-diagnose.py",
    "LEGGIMI.txt": "docs/DIAGNOSTICS.md",
    "PROVE-MANUALI.txt": "docs/DIAGNOSTICS-MANUAL.txt",
}
with zipfile.ZipFile(destination, "w", compression=zipfile.ZIP_DEFLATED) as archive:
    for name, source in files.items():
        data = (root / source).read_bytes().replace(b"\r\n", b"\n")
        info = zipfile.ZipInfo("ananke-diagnostic-kit/" + name, date_time=(2026, 11, 10, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        info.external_attr = 0o100644 << 16
        archive.writestr(info, data)
digest = hashlib.sha256(destination.read_bytes()).hexdigest()
destination.with_suffix(".zip.sha256").write_text(f"{digest}  {destination.name}\n", encoding="ascii")
print(f"{destination}\nSHA256 {digest}")
