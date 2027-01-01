"""V2 reader fault injection against copies of successful evidence (never edits the originals).

Usage: python test_v02_integration_trace_checks.py --manifest selected-evidence.json
The manifest lists caseId/domain/trace from the same V2 run. This tests the reader,
not the game, and requires independently passing Unity evidence first.
"""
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
    entries = {r['caseId']: r for r in json.loads(args.manifest.read_text(encoding='utf-8-sig'))}
    passed = []
    with tempfile.TemporaryDirectory(prefix='v2-reader-') as directory:
        trace = Path(directory)/'mutated.jsonl'

        def verify(case, label, mutate, expected='Fail', domain_failure=False):
            item = entries[case]
            domain = json.loads(Path(item['domain']).read_text(encoding='utf-8-sig'))
            assert checks.evaluate(domain, item['trace'])['verdict'] == 'Pass', 'requires passing source evidence'
            rows = [json.loads(line) for line in Path(item['trace']).read_text(encoding='utf-8-sig').splitlines()]
            mutate(rows)
            if domain_failure:
                domain['failures'] = ['independent domain failure']
                domain['outcomeVerdict'] = 'Fail'
            trace.write_text(''.join(json.dumps(row)+'\n' for row in rows), encoding='utf-8')
            result = checks.evaluate(domain, trace)
            assert result['process'] == expected, (label, result)
            assert result['outcome'] == ('Fail' if domain_failure else 'Pass'), result
            if domain_failure:
                assert result['verdict'] == 'Fail', result
            passed.append(label)

        def first(rows, name):
            return next(r for r in rows if r['eventName'] == name)

        def remove_or_duplicate(rows, duplicate=False):
            event = first(rows, 'StackRequested')
            if duplicate:
                rows.insert(rows.index(event), copy.deepcopy(event))
            else:
                rows.remove(event)
            # Keep the envelope healthy to isolate the scenario assertion from seq-gap detection.
            for index, row in enumerate(rows, 1): row['seq'] = str(index)
            rows[-1]['health'].update(lastWrittenSeq=str(len(rows)-1), written=str(len(rows)-1))

        # Keep historic manifests usable when the new death-window case is absent.
        if 'Damage.Window' in entries:
            verify('Damage.Window', 'dead cast falsely accepted by policy',
                   lambda r: first(r, 'CastRejected').update(reason='PendingCast'))
            verify('Damage.Window', 'AI decision after death',
                   lambda r: first(r, 'AIChoice').update(tick='301'))

        cc = 'V2.Projectile.Rooted'
        verify(cc, 'wrong causal effect despite matching domain',
               lambda r: first(r, 'ChainRequested')['links'].update(causedByEffectId='foreign'))
        verify(cc, 'missing Stack request with healthy envelope', remove_or_duplicate, 'Inconclusive')
        verify(cc, 'duplicate Stack request', lambda r: remove_or_duplicate(r, True))
        verify(cc, 'CC expires one tick late',
               lambda r: first(r, 'StackEnded').update(tick=str(int(first(r, 'StackEnded')['tick'])+1)))
        verify('V2.AI.Allow', 'AI target replacement',
               lambda r: first(r, 'TargetPrepared')['links'].update(targetId='foreign'))
        verify('V2.Chains.Miss', 'wrong classified exit with equal no-hit result',
               lambda r: first(r, 'EffectEnded').update(reason='MovementBlocked'))
        verify('V2.EnemySelfDamage10', 'Trigger damage loses consumption causality',
               lambda r: checks.damage_results(r)[0]['links'].update(effectId='foreign'))
        verify('V2.NaturalLifetime', 'incomplete footer is not domain failure', lambda r: r.pop(), 'Inconclusive')
        verify('V2.NaturalLifetime', 'domain FAIL preserved despite incomplete footer', lambda r: r.pop(), 'Inconclusive', True)
    print(json.dumps({'passed': len(passed), 'checks': passed}, indent=2))


if __name__ == '__main__':
    main()
