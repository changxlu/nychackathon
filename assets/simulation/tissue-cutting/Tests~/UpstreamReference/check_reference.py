#!/usr/bin/env python3
"""Offline check of stored outputs via invariants and hand-checkable anchors, not a producer."""
# SPDX-License-Identifier: MIT (synthetic reference harness only)
import argparse
import csv
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
TOL = 2e-12

def require(ok, message):
    if not ok:
        raise ValueError(message)


def read(path):
    with path.open(encoding='ascii', newline='') as f:
        return list(csv.DictReader(f))


def vec(row, keys):
    return [float(row[k]) for k in keys]


def maxnorm(a, b):
    return max(abs(x-y) for x,y in zip(a,b))


def check(root):
    ins = read(root/'distance_inputs.csv')
    outs = read(root/'distance_vectors.csv')
    require(len(ins) == len(outs) == 13, 'expected 13 single-edge rows')
    require(len(set(r['id'] for r in ins)) == len(ins), 'duplicate ids')
    by_id = {r['id']:r for r in outs}
    max_balance = 0.
    max_aug = 0.
    guard_rows = []
    for fixture, r in zip(ins, outs):
        tag = fixture['id']
        require(all(r[k] == v for k,v in fixture.items()), 'input mismatch for ' + tag)
        require(all(math.isfinite(float(v)) for k,v in r.items() if k != 'id'), 'nonfinite ' + tag)
        a, b = vec(r,['p0'+s for s in 'xyz']), vec(r,['p1'+s for s in 'xyz'])
        da, db = vec(r,['d'+s+'0' for s in 'xyz']), vec(r,['d'+s+'1' for s in 'xyz'])
        w0,w1,rest,g,dt,lin,lout = vec(r,'w0 w1 rest compliance dt lambda_in lambda_out'.split())
        dist = math.dist(a,b)
        if dist <= 1e-6 or w0 + w1 + g/dt**2 <= 1e-6:
            require(da == db == [0.,0.,0.] and lin == lout, 'guard moved a particle or lambda: '+tag)
            guard_rows.append(tag)
            continue
        # Corrections must point along the gradient and have the inverse-mass-scaled magnitudes.
        n = [(x-y)/dist for x,y in zip(a,b)]
        balance = max(maxnorm(da,[w0*(lout-lin)*v for v in n]), maxnorm(db,[-w1*(lout-lin)*v for v in n]))
        require(balance < TOL, 'gradient or mass-sharing invariant: '+tag)
        max_balance = max(max_balance,balance)
        final = math.dist([x+y for x,y in zip(a,da)], [x+y for x,y in zip(b,db)])
        aug = abs(final - rest + (g/dt**2)*lout)
        require(aug < TOL, 'augmented equality after isolated projection: '+tag)
        max_aug=max(max_aug,aug)
    require(guard_rows == ['coincident','below_direction_epsilon','hard_both_pinned'], 'guard coverage')
    anchors = {'hard_equal':(.001,-.001,-.001), 'soft_pinned':(0,-.001,-.001),
               'soft_pinned_half_dt':(0,-.0004,-.0004), 'soft_pinned_double_dt':(0,-.0016,-.0016),
               'soft_pinned_stiffer':(0,-.0016,-.0016)}
    for key, expected in anchors.items():
        require(maxnorm(vec(by_id[key],['dx0','dx1','lambda_out']),expected)<TOL,'closed-form anchor '+key)
    chain = json.loads((root/'chain_input.json').read_text(encoding='ascii'))
    cr = read(root/'chain_convergence.csv')
    require([int(r['sweep']) for r in cr] == chain['record_after_sweeps'], 'incomplete convergence record')
    start=chain['xyz_m']; edges=chain['edges_in_solver_order']; dt=chain['dt_s']; levels=[]
    for i,r in enumerate(cr):
        require(all(math.isfinite(float(v)) for v in r.values()), 'chain contains nonfinite value')
        pts=[vec(r,[f'p{j}{a}_m' for a in 'xyz']) for j in range(len(start))]
        la=vec(r,[f'lambda{j}_kg_m' for j in range(len(edges))]);
        if i==0:
            require(pts == start and all(v==0 for v in la), 'seed geometry/initial lambda mismatch')
        for j,w in enumerate(chain['inverse_mass_1_per_kg']):
            if not w:
                require(pts[j] == start[j], 'chain pinned node moved')
        residual=[math.dist(pts[a],pts[b])-v for (a,b),v in zip(edges,chain['rest_m'])]
        max_c=max(map(abs,residual)); rms=math.sqrt(sum(x*x for x in residual)/len(residual))
        max_augmented=max(abs(v+g*l/dt**2) for v,g,l in zip(residual,chain['compliance_m_per_N'],la))
        require(maxnorm([max_c,rms,max_augmented],vec(r,['max_abs_C_m','rms_C_m','max_abs_augmented_C_m'])) < TOL, 'convergence report disagrees with recorded positions/multipliers')
        levels.append(max_augmented)
    require(all(q<p for p,q in zip(levels,levels[1:])) and levels[-1] < 1e-6, 'augmented residual did not converge on the published graph')
    require(math.dist(pts[-1],start[-1]) > .001, 'chain free end did not move')
    return {'ok':True, 'isolated_rows':len(outs), 'closed_form_anchor_rows':len(anchors),
            'guard_rows':guard_rows, 'isolated_max_mass_gradient_error_m':max_balance,
            'isolated_max_augmented_equality_error_m':max_aug, 'chain_recorded_sweeps':chain['record_after_sweeps'],
            'chain_initial_max_abs_augmented_m':levels[0], 'chain_final_max_abs_augmented_m':levels[-1],
            'chain_final_max_abs_geometric_stretch_m':max_c,'chain_free_end_total_motion_m':math.dist(pts[-1],start[-1])}


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--fixtures',type=Path,default=HERE)
    print(json.dumps(check(p.parse_args().fixtures),indent=2))
