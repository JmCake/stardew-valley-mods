"""Convert the verified Offline Stardew Valley Wiki zh snapshot to searchable text."""

import argparse
import json
from html.parser import HTMLParser
from pathlib import Path
import re
from urllib.parse import quote
from zipfile import ZIP_DEFLATED, ZipFile


VOID = set("area base br col embed hr img input link meta param source track wbr".split())
BLOCK = set("h1 h2 h3 h4 h5 h6 p pre ul ol dl blockquote tr br hr".split())
SKIP = set("style script noscript svg math blockquote".split())
SKIP_CLASSES = set("mw-editsection navbox navbox-styles toc metadata printfooter quotetable squotetable".split())
ROOT = "https://zh.stardewvalleywiki.com/"


class WikiPage(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.stack = []
        self.heading_depth = 0
        self.article_depth = 0
        self.skip_depth = 0
        self.heading = []
        self.parts = []
        self.summary = ""

    def handle_starttag(self, tag, attributes):
        attrs = dict(attributes)
        if tag == "meta" and attrs.get("name") == "description":
            self.summary = attrs.get("content", "")
        depth = len(self.stack) + 1
        if tag not in VOID:
            self.stack.append(tag)
        if attrs.get("id") == "firstHeading":
            self.heading_depth = depth
        classes = set(attrs.get("class", "").split())
        if "mw-parser-output" in classes and tag == "div" and not self.article_depth:
            self.article_depth = depth
        if not self.article_depth or self.skip_depth:
            return
        if tag not in VOID and (tag in SKIP or classes & SKIP_CLASSES or "navigation-not-searchable" in classes):
            self.skip_depth = depth
        elif tag in BLOCK:
            self.parts.append("\n")
        elif tag in ("li", "dt", "dd"):
            self.parts.append("\n• ")
        elif tag in ("td", "th"):
            self.parts.append(" │ ")

    def handle_endtag(self, tag):
        if tag not in self.stack:
            return
        while self.stack:
            depth = len(self.stack)
            current = self.stack.pop()
            if depth == self.skip_depth:
                self.skip_depth = 0
            if depth == self.heading_depth:
                self.heading_depth = 0
            if depth == self.article_depth:
                self.article_depth = 0
            if current == tag:
                break
        if self.article_depth and not self.skip_depth and tag in BLOCK:
            self.parts.append("\n")

    def handle_data(self, data):
        normalized = re.sub(r"\s+", " ", data)
        if self.heading_depth:
            self.heading.append(normalized)
        if self.article_depth and not self.skip_depth:
            self.parts.append(normalized)

    def article(self):
        lines = []
        for line in "".join(self.parts).splitlines():
            text = re.sub(r" {2,}", " ", line).strip(" │")
            text = re.sub(r"(?: *│ *){2,}", " │ ", text)
            if text:
                lines.append(text)
            elif lines and lines[-1]:
                lines.append("")
        return "".join(self.heading).strip(), "\n".join(lines).strip()


def convert(extracted: Path, target: Path):
    manifest = json.loads((extracted / "manifest.json").read_text(encoding="utf-8"))
    pages = sorted((extracted / "content" / "zh" / "pages").glob("*.html"))
    expected = manifest["languages"]["zh"]["pages"]
    if len(pages) != expected:
        raise ValueError(f"Expected {expected} Chinese pages, found {len(pages)}")
    target.parent.mkdir(parents=True, exist_ok=True)
    temporary = target.with_suffix(".partial")
    index = []
    with ZipFile(temporary, "w", compression=ZIP_DEFLATED, compresslevel=6) as archive:
        for path in pages:
            parser = WikiPage()
            html = path.read_text(encoding="utf-8")
            parser.feed(html)
            parser.close()
            title, article = parser.article()
            if not title or not article:
                continue
            revision = re.search(r"oldid=(\d+)", html)
            slug = quote(title.replace(" ", "_"), safe="/")
            url = ROOT + slug if revision is None else ROOT + "mediawiki/index.php?title=" + slug + "&oldid=" + revision[1]
            description = parser.summary or " ".join(article.splitlines()[:6])
            index.append({"id": path.stem, "title": title, "summary": description[:300], "url": url})
            archive.writestr(f"pages/{path.stem}.txt", article)
        archive.writestr("index.json", json.dumps({
            "snapshot": manifest["generated_at"][:10], "pages": index
        }, ensure_ascii=False, separators=(",", ":")))
    temporary.replace(target)
    print(f"Imported {len(index)} of {expected} Chinese pages ({target.stat().st_size:,} bytes).")


if __name__ == "__main__":
    arguments = argparse.ArgumentParser(description=__doc__)
    arguments.add_argument("extracted", type=Path)
    arguments.add_argument("target", type=Path)
    options = arguments.parse_args()
    convert(options.extracted, options.target)
