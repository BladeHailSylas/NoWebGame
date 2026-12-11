"""T08 reader regressions against a copy of successful asset-backed evidence."""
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
    parser.add_argument('--domain', required=True, type=Path)
    parser.add_argument('--trace', required=True, type=Path)
    args = parser.parse_args()
    domain = json.loads(args.domain.read_text(encoding='utf-8-sig'))
    assert checks.evaluate(domain, args.trace)['verdict'] == 'Pass'
    original = [json.loads(line) for line in args.trace.read_text(encoding='utf-8-sig').splitlines()]
    passed = []
    with tempfile.TemporaryDirectory(prefix='v4-retry-reader-') as directory:
        path = Path(directory) / 'copy.jsonl'

        def verify(label, mutate, expected='Fail', domain_fail=False):
            rows = copy.deepcopy(original)
            d = copy.deepcopy(domain)
            mutate(rows)
            if domain_fail:
                d['failures'] = ['independent domain failure']
            path.write_text('\n'.join(json.dumps(r) for r in rows), encoding='utf-8')
            result = checks.evaluate(d, path)
            assert result['verdict'] == expected, (label, result)
            passed.append(label)

        def event(rows, name):
            return next(r for r in rows if r['eventName'] == name)

        def change_value(row, name, val):
            field = next(v for v in row['values'] if v['name'] == name)
            field[field['kind']] = val

        verify('slot queue causal link', lambda r: event(r, 'StackRequested')['links'].update(effectId='wrong'))
        verify('zero slot must deliver zero', lambda r: change_value(next(x for x in r if x['eventName'] == 'StackRequested' and checks.value(x, 'amount') == 0), 'amount', 1))
        verify('preparation failure retains state', lambda r: change_value(event(r, 'TriggerPrepared'), 'retained', False))
        verify('consume triggered by retry request', lambda r: event(r, 'TriggerConsumed')['links'].update(requestId='wrong'))
        verify('expiry boundary 300', lambda r: next(x for x in r if x['eventName'] == 'StackEnded' and x['reason'] == 'Expired').update(tick='999999'))
        verify('real Buff must match independent expected result', lambda r: change_value(event(r, 'BuffContributionChanged'), 'attackAfter', 120))
        verify('missing footer', lambda r: r.pop(), 'Inconclusive')
        verify('domain failure survives missing footer', lambda r: r.pop(), 'Fail', True)
    print(json.dumps({'passed': len(passed), 'checks': passed}, indent=2))


if __name__ == '__main__':
    main()
