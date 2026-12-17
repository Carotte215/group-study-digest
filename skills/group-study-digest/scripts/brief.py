"""Typeset a validated discussion digest without reading the chat archive."""
import io
import json
import os
import re
import sys
from pathlib import Path
import reportlab
from reportlab.lib.colors import HexColor
from reportlab.lib.pagesizes import A4
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen.canvas import Canvas

spec = json.load(sys.stdin.buffer)
english = spec.get("language") == "en"
if english:
    fonts = Path(reportlab.__file__).parent / "fonts"
    filenames = ("Vera.ttf", "VeraBd.ttf")
else:
    fonts = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
    filenames = ("msyh.ttc", "msyhbd.ttc")
for family, filename in zip(("Regular", "Bold"), filenames):
    path = os.environ.get("GROUP_STUDY_FONT_" + family.upper(), str(fonts / filename))
    pdfmetrics.registerFont(TTFont(family, path, subfontIndex=0))

W, H = A4
M = 53
ink, body, accent, muted = "#152F34", "#283F46", "#086D64", "#536C71"
out = io.BytesIO()
pdf = Canvas(out, pagesize=(W, H), pageCompression=1)
pdf.setTitle(spec["title"] + " · " + spec["date"])
pdf.setAuthor("Group Study Digest")


def put(x, top, value, size, color=body, face="Regular", right=False):
    pdf.setFillColor(HexColor(color))
    pdf.setFont(face, size)
    draw = pdf.drawRightString if right else pdf.drawString
    draw(x, H - top, value)


def rule(top):
    pdf.setStrokeColor(HexColor("#94B7AE"))
    pdf.setLineWidth(.65)
    pdf.line(M, H - top, W - M, H - top)


def wrap(text, face, size, width):
    """Keep identifiers and closing punctuation together in mixed Chinese text."""
    def measure(s):
        return pdfmetrics.stringWidth(s, face, size)

    if english:
        tokens = re.findall(r"\s*\S+", text)
    else:
        tokens = re.findall(r"[（《「“【]?(?:[a-zA-Z0-9_#]+(?:[.+%/#_-][a-zA-Z0-9_]*)*|.)[，。！？：、）】》」”％…]*", text)
    line = ""
    for word in tokens:
        if measure(line + word) > width:
            if line.strip():
                yield line.strip()
            line = ""
            for ch in (word.lstrip() if english else word):
                if measure(line + ch) > width:
                    yield line
                    line = ""
                line += ch
        else:
            line += word
    if line.strip():
        yield line.strip()


# Each paragraph has a leading gap and a line height. Keep related paragraphs
# together across page turns. If one topic exceeds a page, split at a paragraph.
def para(text, size=11.6, step=19, gap=5, color=body, face="Regular", bullet=False):
    lines = list(wrap(text, face, size, W - 2 * M - (15 if bullet else 0)))
    return gap + step * len(lines), (lines, size, step, gap, color, face, bullet)


def section(title):
    return para(title, 16, 24, 0, accent, "Bold")


def groups():
    for key, label in (("topics", ""), ("careers", "Internships and jobs" if english else "实习与求职"),
                       ("resources", "Shared resources" if english else "群里分享的资料")):
        for i, item in enumerate(spec.get(key, [])):
            parts = [section(label)] if label and i == 0 else []
            if key == "resources":
                parts.append(para(item["title"], 12, 18, 6 if parts else 0, accent, "Bold"))
                parts.append(para(item["summary"], 11.2, 18, 2))
            else:
                title = item["title"]
                if key == "careers":
                    title = item["source"] + "  ·  " + title
                parts.append(para(title, 15, 23, 8 if parts else 0, ink, "Bold"))
                parts.append(para(item["summary"]))
                parts.extend(para(text, gap=4, bullet=True) for text in item.get("views", []))
                if item.get("takeaway"):
                    parts.append(para(item["takeaway"], gap=5, color=accent))
            yield (12 if key == "resources" and i else 20), parts


def height(parts):
    return sum(h for h, _ in parts)


def draw(y, part):
    lines, size, step, gap, color, face, bullet = part
    y += gap
    if bullet:
        pdf.setFillColor(HexColor(accent))
        pdf.circle(M + 4.5, H - y - size * .74, 1.65, fill=1, stroke=0)
    for line in lines:
        put(M + (15 if bullet else 0), y + size * 1.05, line, size, color, face)
        y += step
    return y


def header():
    rule(40)
    put(M, 61, spec["date"], 10, accent)
    if pdf.getPageNumber() > 1:
        size = 10
        if english:
            size = min(size, 10 * (W - 2 * M - 90) / pdfmetrics.stringWidth(spec["title"], "Regular", 10))
        put(W - M, 61, spec["title"], size, muted, right=True)
        return 82
    y = draw(71, para(spec["title"], 23, 32, 0, ink, "Bold")[1])
    if spec.get("intro"):
        y = draw(y, para(spec["intro"], 12, 20, 11)[1])
    return y


def end_page():
    rule(H - 49)
    size = 9
    if english:
        size = min(size, 9 * (W - 2 * M - 25) / pdfmetrics.stringWidth(spec["note"], "Regular", 9))
    put(M, H - 31, spec["note"], size, muted)
    put(W - M, H - 31, str(pdf.getPageNumber()), 9, muted, right=True)
    pdf.showPage()


blocks = list(groups())
# Fit brief snapshots on a shorter sheet while using standard A4 for full issues.
if sum(gap + height(parts) for gap, parts in blocks) < 315:
    W, M = 464, 37
    blocks = list(groups())
    title = para(spec["title"], 23, 32, 0, ink, "Bold")[0]
    lead = para(spec["intro"], 12, 20, 11)[0] if spec.get("intro") else 0
    H = min(H, max(438, 71 + title + lead + sum(g + height(p) for g, p in blocks) + 90))
    pdf.setPageSize((W, H))

cursor = header()
bottom = H - 70
for index, (gap, parts) in enumerate(blocks):
    if index and cursor + gap + height(parts) > bottom:
        end_page()
        cursor = header()
        gap = 0
    cursor += gap
    for h, part in parts:
        if cursor + h > bottom:
            end_page()
            cursor = header()
        cursor = draw(cursor, part)
end_page()
pdf.save()
sys.stdout.buffer.write(out.getvalue())
