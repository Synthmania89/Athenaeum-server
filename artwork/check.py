#!/usr/bin/env python3
"""Reads artwork/index.json as the server does, and says what is wrong with it. Nothing to install."""
import json, os, re, struct, sys

HERE = os.path.dirname(os.path.abspath(__file__))
KINDS = {"backdrop": (16 / 9, 1920), "banner": (16 / 5, 1920), "poster": (2 / 3, 1000), "cover": (2 / 3, 1000), "audiobookCover": (1, 1500)}
IDS = ["wikidata", "openlibrary", "audiosilo", "bookbrainz", "anilist", "mangadex", "comicvine"]
FREE = re.compile(r"^(public domain|cc0( 1\.0)?|cc by(-sa)? [1-4]\.0)$", re.I)
LIMIT = 3 * 1024 * 1024


def size(path):
    """Width and height of a PNG, a JPEG or a WebP, from its first bytes."""
    d = open(path, "rb").read()
    if d[:8] == b"\x89PNG\r\n\x1a\n":
        return struct.unpack(">II", d[16:24])
    if d[:4] == b"RIFF" and d[8:12] == b"WEBP":
        if d[12:16] == b"VP8 ":
            w, h = struct.unpack("<HH", d[26:30])
            return w & 0x3FFF, h & 0x3FFF
        if d[12:16] == b"VP8L":
            b = struct.unpack("<I", d[21:25])[0]
            return (b & 0x3FFF) + 1, (b >> 14 & 0x3FFF) + 1
        if d[12:16] == b"VP8X":
            return int.from_bytes(d[24:27], "little") + 1, int.from_bytes(d[27:30], "little") + 1
    if d[:2] == b"\xff\xd8":
        i = 2
        while i + 9 < len(d):
            if d[i] != 0xFF:
                i += 1
            elif 0xC0 <= d[i + 1] <= 0xCF and d[i + 1] not in (0xC4, 0xC8, 0xCC):
                h, w = struct.unpack(">HH", d[i + 5:i + 9])
                return w, h
            elif d[i + 1] == 0xFF or 0xD0 <= d[i + 1] <= 0xD8:
                i += 1 if d[i + 1] == 0xFF else 2
            else:
                i += 2 + struct.unpack(">H", d[i + 2:i + 4])[0]
    return None


def look(a):
    """What is wrong with one picture."""
    if a.get("kind") not in KINDS:
        yield f"kind must be one of {', '.join(KINDS)}"
        return
    if not str(a.get("author") or "").strip():
        yield "author is missing"
    if not FREE.match(str(a.get("license") or "")):
        yield f"license {a.get('license')!r} is not a free one (Public domain, CC0 1.0, CC BY 4.0, CC BY-SA 4.0)"
    for k in ("licenseUrl", "page"):
        if a.get(k) and not str(a[k]).startswith("https://"):
            yield f"{k} must begin with https://"
    m = a.get("match") or {}
    if not isinstance(m.get("isbn", []), list):
        yield "isbn is a list"
    if not (m.get("isbn") or any(m.get(k) for k in IDS) or (m.get("title") and m.get("author"))):
        yield "match must say for which book it is: an isbn, a number at a source, or a title with its author"
    url = str(a.get("url") or "")
    if not re.fullmatch(r"art/[a-z0-9][a-z0-9._-]*\.(webp|jpg|jpeg|png)", url):
        yield "url must be a file of artwork/art, in small letters: art/dracula-backdrop.webp"
        return
    path = os.path.join(HERE, url)
    if not os.path.isfile(path):
        yield f"{url} is not there"
        return
    if os.path.getsize(path) > LIMIT:
        yield f"{url} is larger than 3 MB"
    real = size(path)
    if not real:
        yield f"{url} is not a WebP, a JPEG or a PNG"
        return
    ratio, least = KINDS[a["kind"]]
    if [a.get("width"), a.get("height")] != list(real):
        yield f"width and height are {real[0]} and {real[1]}"
    if abs(real[0] / real[1] / ratio - 1) > .08:
        yield f"the shape is not that of a {a['kind']}"
    if real[0] < least:
        yield f"{real[0]} pixels wide: {least} at least"


def main():
    index = json.load(open(os.path.join(HERE, "index.json"), encoding="utf-8"))
    wrong = [f"{a.get('url')}: {p}" for a in index["artwork"] for p in look(a)]
    used = {a.get("url") for a in index["artwork"]}
    if os.path.isdir(os.path.join(HERE, "art")):
        wrong += [f"art/{f}: not in index.json" for f in os.listdir(os.path.join(HERE, "art")) if not f.startswith(".") and f"art/{f}" not in used]
    print("\n".join(wrong) or f"{len(index['artwork'])} pictures, all good")
    sys.exit(1 if wrong else 0)


main()
