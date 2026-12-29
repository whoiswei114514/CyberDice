# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

"""Build a distribution from the public project files, never the build directory."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

root = Path(__file__).resolve().parents[1]
artifacts = ["CyberDice.exe", "CyberDice.cap"]
docs = ["README.md", "LICENSE", "使用说明.md", "CyberDice.png", "D100.png",
        "D100-faces.png", "Random.png", ".gitignore", ".gitattributes"]
patterns = ["source/*.ps1", "source/*.py", "source/card/*.java", "source/desktop/*.cs",
            "source/desktop/Main.xaml", "source/desktop/Dice.ico", "source/desktop/Shapes.txt",
            "source/desktop/Voronoi.bin", "tests/*.cs", "tests/*.py", "tests/*.ps1", "tools/*.py"]
files = [root/name for name in artifacts + docs]
for pattern in patterns:
    found = sorted(root.glob(pattern))
    if not found:
        raise FileNotFoundError(pattern)
    files.extend(found)

archive = root/"CyberDice-Windows.zip"
with ZipFile(archive, "w", compression=ZIP_DEFLATED, compresslevel=9) as out:
    for f in files:
        if f.is_symlink() or not f.resolve().is_relative_to(root):
            raise ValueError(f)
        out.write(f, "CyberDice/"+f.relative_to(root).as_posix())

with ZipFile(archive) as src:
    if src.testzip() or len(src.namelist()) != len(files):
        raise ValueError("ZIP integrity check failed")
    for f in files:
        if src.read("CyberDice/"+f.relative_to(root).as_posix()) != f.read_bytes():
            raise ValueError(f)

sums = "".join(f"{sha256((root/name).read_bytes()).hexdigest()}  {name}\n"
               for name in artifacts+[archive.name, "LICENSE"])
(root/"SHA256SUMS.txt").write_text(sums, encoding="ascii", newline="\n")
print(f"Verified {len(files)} files in {archive.name}.")
