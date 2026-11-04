"""Summarize real-game IK samples; this does not certify mesh deformation."""
import argparse
import collections
import json
import re
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('log', type=Path)
parser.add_argument('output', type=Path)
args = parser.parse_args()
text = args.log.read_text(encoding='utf-8-sig', errors='replace')
samples = collections.defaultdict(list)
pattern = (r'AdaptiveIK ([LR]) item=(\S+) weight=([\d.]+) error=([\d.]+) '
           r'reach=([\d.]+)/([\d.]+) angle=([\d.]+)'
           r'(?: elbow=([\d.]+) wrist=([\d.]+) naturalRoot=(\w+))?')
for hand, item, weight, error, reach, length, angle, elbow, wrist, natural in re.findall(pattern, text):
    if float(weight) < .99:
        continue
    samples[f'{item} {hand}'].append({
        'error_m': float(error), 'reach_m': float(reach), 'length_m': float(length),
        'angle_deg': float(angle), 'elbow_deg': float(elbow) if elbow else None,
        'wrist_deg': float(wrist) if wrist else None, 'natural_root': natural == 'True'})
report = {
    'source': str(args.log.resolve()),
    'self_test_passed': 'AdaptiveIK self-test PASS: 45' in text,
    'exception_lines': [line for line in text.splitlines() if 'Exception' in line],
    'pda_gate_count': len(re.findall('pda=True', text)),
    'camera_modes': sorted(set(re.findall(r'Camera view: (.+)', text))),
    'items': {},
    'limits': 'One sample per second; zero means below printed precision, not guaranteed skin contact. '
              'Weight fades excluded; animation transitions may remain. '
              'Mesh folds, finger clipping and elbow direction need visual review.'}
for name, rows in samples.items():
    errors = sorted(row['error_m'] for row in rows)
    reachable = [row['error_m'] for row in rows if row['reach_m'] < row['length_m'] - .001]
    report['items'][name] = {
        'samples': len(rows), 'median_error_mm': round(errors[len(errors)//2]*1000, 2),
        'max_error_mm': round(max(errors)*1000, 2),
        'max_reachable_error_mm': round(max(reachable)*1000, 2) if reachable else None,
        'max_angle_deg': max(row['angle_deg'] for row in rows),
        'max_wrist_deg': max((row['wrist_deg'] for row in rows if row['wrist_deg'] is not None), default=None),
        'natural_root_samples': sum(row['natural_root'] for row in rows)}
args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(report, ensure_ascii=False, indent=2))
