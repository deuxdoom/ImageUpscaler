"""Subset local Pretendard for the offline page. No font hinting; OFL reserved names renamed."""
from pathlib import Path
from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parent.parent
SITE = ROOT / "docs" / "site"
text = "".join(path.read_text(encoding="utf-8") for path in [SITE / "index.template.html", SITE / "site.js"])
characters = set(text) | {chr(code) for code in range(32, 127)}
output = SITE / "fonts"
output.mkdir(parents=True, exist_ok=True)
for weight in ["Regular", "SemiBold"]:
    font = TTFont(ROOT / "assets" / "fonts" / f"Pretendard-{weight}.otf", recalcTimestamp=False)
    options = subset.Options()
    options.hinting = False
    options.flavor = "woff2"
    options.layout_features = ["*"]
    options.name_IDs = [0, 1, 2, 3, 4, 5, 6, 13, 14, 16, 17]
    cutter = subset.Subsetter(options=options)
    cutter.populate(unicodes={ord(char) for char in characters})
    cutter.subset(font)
    family = "ImageUpscaler Site Sans"
    names = {1: family, 2: weight, 3: f"ImageUpscalerSite-{weight}-1", 4: f"{family} {weight}", 6: f"ImageUpscalerSite-{weight}", 16: family, 17: weight}
    for record in font["name"].names:
        if record.nameID in names:
            record.string = names[record.nameID].encode(record.getEncoding())
    if "CFF " in font:
        cff = font["CFF "].cff
        top = cff.topDictIndex[0]
        top.FamilyName = family
        top.FullName = f"{family} {weight}"
        cff.fontNames = [f"ImageUpscalerSite-{weight}"]
    font.flavor = "woff2"
    target = output / f"imageupscaler-site-{weight.lower()}.woff2"
    font.save(target)
    print(f"{target.relative_to(ROOT)}: {target.stat().st_size} bytes, no hinting")
