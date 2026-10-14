"""Assemble MSTrans 1.10 source: ILSpy-decompiled 1.9.9 code + real 1.9.3 XAML.
Strips XAML-generated members (InitializeComponent, Connect, _contentLoaded, x:Name fields)
so the WPF build regenerates them from the real .xaml files."""
import pathlib, re, shutil, sys, os

DECOMP = pathlib.Path(sys.argv[1])          # .../decomp199
XAML_SRC = pathlib.Path(sys.argv[2])        # .../MSTransWindows-1.9.3/Source
POPUP_HELPER = pathlib.Path(sys.argv[3])    # .../popup-fix-1.9.9/helper/PopupLayout199Patch.cs
OCRPACK = pathlib.Path(sys.argv[4])         # .../MSTrans.OcrPack.zip
OUT = pathlib.Path(sys.argv[5])             # .../MSTrans-1.10/src

CODEBEHIND = {"App.cs": "App.xaml", "MainWindow.cs": "MainWindow.xaml",
              "SettingsWindow.cs": "SettingsWindow.xaml", "ConversationWindow.cs": "ConversationWindow.xaml"}

def xnames(xaml: pathlib.Path):
    return set(re.findall(r'x:Name="([^"]+)"', xaml.read_text(encoding="utf-8")))

def strip_generated(text: str, names: set[str]) -> str:
    lines = text.split("\n")
    out = []
    i = 0
    removed_methods = 0
    while i < len(lines):
        line = lines[i]
        # generated methods: attributes block ending with [GeneratedCode("PresentationBuildTasks" ...
        if '[GeneratedCode("PresentationBuildTasks"' in line:
            # walk back over attribute lines already emitted
            while out and out[-1].strip().startswith("["):
                out.pop()
            # skip forward to the method's closing brace at one-tab indentation
            j = i
            while j < len(lines) and lines[j] != "\t}":
                j += 1
            i = j + 1
            # drop one following blank line
            if i < len(lines) and lines[i].strip() == "":
                i += 1
            removed_methods += 1
            continue
        if re.match(r"^\tprivate bool _contentLoaded;\s*$", line):
            i += 1
            if i < len(lines) and lines[i].strip() == "":
                i += 1
            continue
        m = re.match(r"^\tinternal [\w\.<>\[\]\?,\s]+? (\w+);\s*$", line)
        if m and m.group(1) in names:
            i += 1
            if i < len(lines) and lines[i].strip() == "":
                i += 1
            continue
        out.append(line)
        i += 1
    text = "\n".join(out)
    text = re.sub(r"public class (App|MainWindow|SettingsWindow|ConversationWindow) : (Application|Window), IComponentConnector",
                  r"public partial class \1 : \2", text)
    text = re.sub(r"public class (App|MainWindow|SettingsWindow|ConversationWindow) : (Application|Window)\b",
                  r"public partial class \1 : \2", text)
    print(f"  removed {removed_methods} generated methods")
    return text

def main():
    if OUT.exists():
        shutil.rmtree(OUT)
    (OUT / "TransLinguaWindows").mkdir(parents=True)
    (OUT / "Assets").mkdir()
    for cs in sorted((DECOMP / "TransLinguaWindows").glob("*.cs")):
        text = cs.read_text(encoding="utf-8")
        if cs.name == "PopupLayout199Patch.cs":
            text = POPUP_HELPER.read_text(encoding="utf-8")
            print("PopupLayout199Patch.cs: using original helper source")
        elif cs.name in CODEBEHIND:
            names = xnames(XAML_SRC / CODEBEHIND[cs.name])
            print(f"{cs.name}: stripping {len(names)} x:Name fields + generated members")
            text = strip_generated(text, names)
        (OUT / "TransLinguaWindows" / cs.name).write_text(text, encoding="utf-8")
    for xaml in CODEBEHIND.values():
        shutil.copy2(XAML_SRC / xaml, OUT / xaml)
    for asset in ("mstrans.ico", "mstrans-symbol.png"):
        shutil.copy2(XAML_SRC / "Assets" / asset, OUT / "Assets" / asset)
    shutil.copy2(OCRPACK, OUT / "Assets" / "ocr-pack.zip")
    shutil.copy2(XAML_SRC / "app.manifest", OUT / "app.manifest")
    print("done ->", OUT)

main()
