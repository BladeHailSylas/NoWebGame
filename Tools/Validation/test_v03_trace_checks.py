"""V3 reader fault tests against temporary copies of successful evidence."""
import argparse
import copy
import json
from pathlib import Path
import sys
import tempfile
sys.dont_write_bytecode = True
import v02_trace_checks as checks


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--manifest', required=True, type=Path)
    args = parser.parse_args()
    entries = {x['caseId']: x for x in json.loads(args.manifest.read_text(encoding='utf-8-sig'))}
    passed = []
    with tempfile.TemporaryDirectory(prefix='v3-reader-') as folder:
        trace = Path(folder)/'copy.jsonl'

        def test(case, name, mutate, expected='Fail'):
            item = entries[case]
            domain = json.loads(Path(item['domain']).read_text(encoding='utf-8-sig'))
            assert checks.evaluate(domain, item['trace'])['verdict'] == 'Pass', 'source evidence must pass'
            rows = [json.loads(line) for line in Path(item['trace']).read_text(encoding='utf-8-sig').splitlines()]
            mutate(rows)
            trace.write_text(''.join(json.dumps(r)+'\n' for r in rows), encoding='utf-8')
            result = checks.evaluate(domain, trace)
            assert result['process'] == expected and result['outcome'] == 'Pass', (name, result)
            passed.append(name)

        def first(rows, event): return checks.events(rows, event)[0]
        def change_value(row, key, new):
            value = next(v for v in row['values'] if v['name'] == key)
            value[value['kind']] = new

        compound = 'T12.Compound30'
        session = 'T13.GameplaySession1'
        test(compound, 'clock replaced mid-run', lambda r: checks.checkpoint(r,'cycleStart')[1].update(clockId='foreign'))
        test(compound, '600 Tick cadence changed', lambda r: checks.checkpoint(r,'cycleStart')[1].update(tick='999999'))
        test(compound, 'wrong cumulative HP despite matching domain', lambda r: change_value(checks.damage_results(r)[0],'hpAfter',9998))
        test(compound, 'extra root cost', lambda r: change_value(first(r,'CastCommitted'),'manaAfter',999))
        test(compound, 'missing footer remains inconclusive', lambda r: r.pop(), 'Inconclusive')
        test(session, 'old session HP carried into new session', lambda r: change_value(next(x for x in checks.events(r,'ScenarioSnapshot') if x['phase']=='entity'),'hp',999))
        test(session, 'Trigger quantity not fully consumed', lambda r: change_value(first(r,'TriggerConsumed'),'amount',2))
        test(session, 'CC refresh increases restriction', lambda r: change_value(next(x for x in checks.events(r,'CCContributionChanged') if checks.value(x,'action')=='refresh'),'movementAfter',99))
        def duplicate_boundary(rows):
            begin = first(rows,'ScenarioStarted'); rows.insert(rows.index(begin),copy.deepcopy(begin))
            for i,row in enumerate(rows,1): row['seq']=str(i)
            rows[-1]['health'].update(lastWrittenSeq=str(len(rows)-1),written=str(len(rows)-1))
        test(session, 'duplicate scenario boundary rejected', duplicate_boundary)
    print(json.dumps({'passed':len(passed),'checks':passed},indent=2))


if __name__ == '__main__':
    main()
