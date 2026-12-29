"""Check the real Damage.Batch trace and negative cases without altering evidence."""
import argparse
import copy
import json
import tempfile
from pathlib import Path

import v02_trace_checks as checks


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('domain', type=Path)
    args = parser.parse_args()
    domain = json.loads(args.domain.read_text(encoding='utf-8-sig'))
    assert domain['caseId'] == 'Damage.Batch'
    source = Path(domain['traceFile'])
    assert checks.evaluate(domain, source)['verdict'] == 'Pass'
    rows = [json.loads(line) for line in source.read_text(encoding='utf-8-sig').splitlines()]

    def set_field(event, key, new):
        def mutate(records):
            row = checks.events(records, event)[0]
            val = next(x for x in row['values'] if x['name'] == key)
            val[val['kind']] = new
        return mutate

    cases = {
        'late application': lambda r: checks.damage_results(r)[0].update(tick='2'),
        'wrong receipt tick': set_field('DamageBatchApplied', 'receivedTick', '1'),
        'wrong target': set_field('DamageQueued', 'statsId', 'other'),
        'reordered hits': set_field('DamageContribution', 'order', 3),
        'missing overkill': set_field('DamageContribution', 'excess', 0),
        'wrong total': set_field('DamageBatchApplied', 'total', '100'),
        'wrong calculation': set_field('DamageCalculated', 'damageAfterMitigation', 99),
        'wrong lifetime reason': lambda r: checks.events(r, 'DamageDiscarded')[0].update(reason='other'),
        'wrong damage identity': lambda r: checks.events(r, 'DamageContribution')[0]['links'].update(damageId='foreign'),
    }
    with tempfile.TemporaryDirectory() as tmp:
        trace = Path(tmp) / 'mutated.jsonl'
        for name, mutate in cases.items():
            sample = copy.deepcopy(rows)
            mutate(sample)
            trace.write_text(''.join(json.dumps(r) + '\n' for r in sample), encoding='utf-8')
            result = checks.evaluate(domain, trace)
            assert result['outcome'] == 'Pass' and result['process'] == 'Fail', (name, result)
    print(json.dumps({'passed': len(cases), 'checks': list(cases)}, indent=2))


if __name__ == '__main__':
    main()
