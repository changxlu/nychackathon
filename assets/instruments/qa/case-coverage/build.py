"""Emit a manifest/fixture evidence join, never runtime eligibility or clinical fit."""
import csv
import gzip
import json
import sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
SAMPLES = ROOT / 'unity/tools/samples'
TARGETS = [('grasper_L', 'retract_gallbladder', 'gallbladder', 'pose_contact')]
for tool, step, event in [('clip_applier', 'clip', 'clip_placed'), ('scissors', 'divide', 'cut')]:
    for part in ('duct', 'artery'):
        TARGETS.append((tool, f'{step}_{part}', f'cystic_{part}', event))


def main():
    task = json.loads((SAMPLES / 'tasks/chole_cvs_fixture_stub.json').read_text())
    hits = Counter()
    completed = []
    with gzip.open(SAMPLES / 's_chole_clean_synthetic.jsonl.gz', 'rt') as stream:
        header = json.loads(next(stream))
        if header['task_id'] != task['task_id'] or header['session_id'] != 's_chole_clean_synthetic':
            raise ValueError('Unexpected fixture header')
        for row in map(json.loads, stream):
            event, _, target = row.get('event', '').partition(':')
            if event == 'step_complete':
                completed.append(target)
            elif event in {'clip_placed', 'cut'}:
                hits[row['tool'], target, event] += 1
            elif 'pos' in row and row.get('contact'):
                hits[row['tool'], row['contact'], 'pose_contact'] += 1
    if completed != task['steps'] or not {r[1] for r in TARGETS} <= set(completed):
        raise ValueError('Clean fixture steps differ from task snapshot/mapping')
    writer = csv.writer(sys.stdout, lineterminator='\n')
    writer.writerow('case_id modality tool step target manifest_origin target_evidence synthetic_signal synthetic_count'.split())
    manifests = sorted((ROOT / 'assets').glob('case_*/manifest.json'))
    if not manifests or header['case_id'] not in {p.parent.name for p in manifests}:
        raise ValueError('Fixture case not found')
    for path in manifests:
        case = json.loads(path.read_text())
        labels = {s['id']: s['origin'] for s in case['structures']}
        if len(labels) != len(case['structures']) or path.parent.name != case['case_id']:
            raise ValueError(f'Duplicate structure or case ID mismatch: {path}')
        for tool, step, target, event in TARGETS:
            origin = labels.get(target, 'not_listed')
            status = {'auto': 'scan_label_only', 'hand_modeled': 'teaching_proxy_only',
                      'not_listed': 'blocked_missing_label'}[origin]
            applies = case['case_id'] == header['case_id']
            writer.writerow([case['case_id'], case['modality'], tool, step, target, origin,
                             status, event if applies else 'no_matching_fixture',
                             hits[tool, target, event] if applies else ''])


if __name__ == '__main__':
    main()
