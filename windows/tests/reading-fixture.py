"""Build a small, deterministic, local-only PDF for the native reader checks."""
from pathlib import Path
import sys

from reportlab.lib.colors import HexColor
from reportlab.pdfgen import canvas

def create(output: Path) -> None:
    doc = canvas.Canvas(str(output), pagesize=(450, 540), invariant=1)
    doc.setTitle("FloWord / Reading sample")
    for i, (title, lead, line) in enumerate([
        ("A small beginning", "One clear sentence.", "The next line."),
        ("Finding your rhythm", "Almost done.", "The end."),
    ], start=1):
        doc.setFillColor(HexColor("#14365a"))
        doc.roundRect(22, 388, 406, 128, 12, fill=1, stroke=0)
        doc.setFillColor(HexColor("#94e4c0"))
        doc.setFont("Helvetica-Bold", 11)
        doc.drawString(45, 482, "READING    /    %02d" % i)
        doc.setFillColor(HexColor("#ffffff"))
        doc.setFont("Helvetica-Bold", 25)
        doc.drawString(45, 423, title)
        doc.setFillColor(HexColor("#1f314a"))
        doc.setFont("Helvetica", 16)
        doc.drawString(45, 337, lead)
        doc.drawString(45, 298, line)
        for n, height in enumerate([44, 80, 62, 149, 124, 184]):
            doc.setFillColor(HexColor("#5ca4d7" if n%2==0 else "#138577"))
            doc.roundRect(48+60*n, 58, 45, height, 4, fill=1, stroke=0)
        doc.showPage()
    doc.setFillColor(HexColor("#208584"))
    doc.circle(220, 275, 117, fill=1, stroke=0)
    doc.showPage()
    doc.save()

if __name__ == "__main__":
    create(Path(sys.argv[1]))
