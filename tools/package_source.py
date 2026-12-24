"""Build a local source archive from an explicit allowlist. No network operations."""
import gzip
import hashlib
import io
from pathlib import Path
import sys
import tarfile

root = Path(__file__).resolve().parents[1]
name = "ananke-linux-0.1.0"
files = [root / p for p in ["CMakeLists.txt", "install.sh", "README.md", "PLAN.md", "NOTICE.md", "CREDITS.md", "LICENSE"]]
for folder in ["include", "src", "qml", "scripts", "packaging", "docs", "tests", "tools"]:
    files.extend(p for p in (root / folder).rglob("*")
                 if p.is_file() and "__pycache__" not in p.parts and p.suffix != ".pyc")
out = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else root / "artifacts"
out.mkdir(exist_ok=True)
archive = out / f"{name}.tar.gz"
with archive.open("wb") as raw, gzip.GzipFile(fileobj=raw, mode="wb", filename="", mtime=0) as zipped:
    with tarfile.open(fileobj=zipped, mode="w") as tar:
        for path in sorted(files):
            if path.is_symlink() or not path.resolve().is_relative_to(root):
                raise RuntimeError(f"Refusing source outside workspace: {path}")
            data = path.read_bytes()
            if path.suffix.lower() not in {".png", ".jpg", ".jpeg", ".webp", ".ico"}:
                data = data.replace(b"\r\n", b"\n")
            info = tarfile.TarInfo(f"{name}/{path.relative_to(root).as_posix()}")
            info.size = len(data)
            info.mode = 0o755 if path.suffix == ".sh" else 0o644
            info.mtime = 0
            tar.addfile(info, io.BytesIO(data))
digest = hashlib.sha256(archive.read_bytes()).hexdigest()
archive.with_suffix(archive.suffix + ".sha256").write_text(f"{digest}  {archive.name}\n", encoding="ascii")
print(f"{archive}: {len(files)} files, SHA256 {digest}")
