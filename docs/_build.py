import base64, pathlib, sys

docs = pathlib.Path(r"F:/ai/bento-panel/docs")
shots = docs / "shots"
tpl = (docs / "_template.html").read_text(encoding="utf-8")

mapping = {
    "__IMG_hero__": "theme-ink.png",
    "__IMG_main__": "theme-light.png",
    "__IMG_fly_brightness__": "flyout-brightness.png",
    "__IMG_fly_volume__": "flyout-volume.png",
    "__IMG_fly_mic__": "flyout-mic.png",
    "__IMG_fly_opacity__": "flyout-opacity.png",
    "__IMG_fly_weather__": "flyout-weather.png",
    "__IMG_weather_detail__": "weather-detail.png",
    "__IMG_card_manager__": "card-manager.png",
    "__IMG_edit_mode__": "edit-mode.png",
    "__IMG_compact__": "compact.png",
    "__IMG_theme_fog__": "theme-fog.png",
    "__IMG_theme_graphite__": "theme-graphite.png",
    "__IMG_theme_glass__": "theme-glass.png",
}

out = tpl
for key, fname in mapping.items():
    p = shots / fname
    if not p.exists():
        print(f"MISSING: {p}", file=sys.stderr)
        sys.exit(1)
    b64 = base64.b64encode(p.read_bytes()).decode("ascii")
    data_uri = f"data:image/png;base64,{b64}"
    count = out.count(key)
    if count == 0:
        print(f"PLACEHOLDER NOT FOUND: {key}", file=sys.stderr)
        sys.exit(1)
    out = out.replace(key, data_uri)
    print(f"{fname:24s} {p.stat().st_size/1024:7.1f} KB -> {key}")

dest = pathlib.Path(r"F:/ai/bento-panel/便当面板使用说明书.html")
dest.write_text(out, encoding="utf-8")
print(f"\nOK -> {dest}  ({dest.stat().st_size/1024/1024:.2f} MB)")
