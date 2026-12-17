#!/usr/bin/env python3
"""Map AstraSkins catalog IDs to the inventory art classes shipped by cs2menus."""

import argparse
import json
import re
from pathlib import Path

from generate_definitions import ITEMS_GAME_URL, VdfParser, as_dict, find_items_root, load_text

STYLES = "https://raw.githubusercontent.com/FemboyKZ/mm-cs2menus/2.1.6/workshop/panorama/styles/custom_game/cs2menus"


def catalog_images(data, schema):
    def records(name):
        return json.loads((data / f"{name}.json").read_text(encoding="utf-8"))

    def field(section, index, name):
        return as_dict(as_dict(schema.get(section)).get(str(index))).get(name, "")

    for section in ("weapons", "knives", "gloves"):
        for item in records(section):
            base = item.get("entityName") or item["id"]
            yield base, base if section != "gloves" else "clothing_hands"
            for skin in item["skins"]:
                paint_kit = skin["paintKit"]
                paint = field("paint_kits", paint_kit, "name")
                yield skin["id"], f"{base}_{paint}" if paint_kit else base

    for item in records("agents"):
        yield item["id"], field("items", item["itemDefinitionIndex"], "name")
    for item in records("stickers"):
        material = field("sticker_kits", item["stickerId"], "sticker_material")
        yield item["id"], "sticker__" + material.replace("/", "__")
    for item in records("keychains"):
        yield item["id"], field("keychain_definitions", item["keychainId"], "name")
    for item in records("music_kits"):
        yield "music-" + item["id"], "music__" + field("music_definitions", item["musicKit"], "name")

    yield "weapon_knife", "weapon_knife"
    yield "weapon_knife_t", "weapon_knife_t"
    yield "glove-default", "clothing_hands"
    yield "agent-default-ct", "customplayer_ct_map_based"
    yield "agent-default-t", "customplayer_t_map_based"
    yield "music-default", "music__default"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--items-game", default=ITEMS_GAME_URL)
    parser.add_argument("--styles", default=STYLES, help="Directory or URL containing econ.css and econ_stickers.css")
    parser.add_argument("--data", type=Path, default=Path(__file__).resolve().parents[1] / "data")
    args = parser.parse_args()

    schema = find_items_root(VdfParser(load_text(args.items_game)).parse())
    classes = {
        image.lower(): image
        for name in ("econ", "econ_stickers")
        for image in re.findall(r"^\.img-([\w-]+)\s*\{", load_text(f"{args.styles}/{name}.css"), re.MULTILINE)
    }
    images = {}
    missing = []
    for item_id, image in catalog_images(args.data, schema):
        if image.lower() in classes:
            images[item_id] = classes[image.lower()]
        else:
            missing.append(f"{item_id}: {image}")
    if missing:
        parser.exit(1, "Missing Workshop image classes:\n" + "\n".join(missing) + "\n")

    output = args.data / "preview_images.json"
    output.write_text(json.dumps(images, sort_keys=True, indent=2) + "\n", encoding="utf-8")
    print(f"Wrote {len(images)} verified image mappings to {output}")


if __name__ == "__main__":
    main()
