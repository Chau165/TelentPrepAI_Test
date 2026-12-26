"""Fail-closed coordinate contract for generated pure quadratic plots."""
import re
from xml.etree import ElementTree as ET


def check_parabola_svg(svg: str) -> bool:
    try:
        root = ET.fromstring(svg)
        # Only our explicit affine plot contract is accepted; arbitrary SVG
        # transforms/paths are not assumed mathematically valid.
        a, ox, oy, sx, sy = map(float, root.attrib['data-quadratic'].split(','))
        if not a or not sx or not sy or any('transform' in e.attrib for e in root.iter()):
            return False
        curve = next(e for e in root.iter() if e.attrib.get('data-role') == 'quadratic-curve')
        values = list(map(float, re.findall(r'-?\d+(?:\.\d+)?', curve.attrib['d'])))
        if len(values) != 6 or not re.fullmatch(r'M[-\d. ]+Q[-\d. ]+',curve.attrib['d']):
            return False
        for t in (0,.25,.5,.75,1):
            x=(1-t)**2*values[0]+2*t*(1-t)*values[2]+t*t*values[4]
            y=(1-t)**2*values[1]+2*t*(1-t)*values[3]+t*t*values[5]
            if abs(y-(oy-sy*a*((x-ox)/sx)**2))>1e-5:
                return False
        axes = next(e for e in root.iter() if e.attrib.get('data-role') == 'axes')
        if axes.attrib['d'] != f'M52 {oy:g}H660 M{ox:g} 110V390':
            return False
        points=[e for e in root.iter() if e.tag.endswith('circle')]
        return len(points)>=5 and all(abs(float(e.attrib['cy'])-(oy-sy*a*((float(e.attrib['cx'])-ox)/sx)**2))<1e-4 for e in points)
    except (ValueError,KeyError,StopIteration,ET.ParseError):
        return False
