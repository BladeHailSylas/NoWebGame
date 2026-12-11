"""Small reader fault tests. Synthetic records test the reader, not game behavior."""
import copy
import json
import subprocess
import sys
sys.dont_write_bytecode = True
import tempfile
from pathlib import Path
import v02_trace_checks as checks


def v(name, val):
    kind = 'integer' if isinstance(val, int) else 'text'
    return {'name': name, 'kind': kind, kind: val, 'known': True, 'valid': True}


def sample():
    def row(name, category='Stack', values=None, tick=''):
        return {'eventName': name, 'category': category, 'values': values or [], 'tick': tick,
                'sessionId': 'synthetic', 'configEpoch': 1, 'truncated': False}
    rows = [row('SessionStarted', 'Health')]
    rows[0]['session'] = {'categories': 'All', 'actorFilter': ''}
    marker = [v('runId', 'test'), v('testId', 'T09.Variable120')]
    rows.append(row('ScenarioStarted', 'Scenario', marker))
    for tick, before, request, after in [(0,0,1,1),(120,1,1,2),(240,2,1,3),
                                        (241,3,0,3),(300,3,-3,0),(420,0,1,1),(421,1,3,3)]:
        rows.append(row('StackChanged', values=[v('before', before), v('requested', request),
                    v('after', after), v('appliedDelta', after-before)], tick=str(tick)))
    rows.append(row('ScenarioEnded', 'Scenario', marker))
    rows.append(row('SessionEnded', 'Health'))
    rows[-1].update(phase='drained', health={'incomplete': False})
    for i, r in enumerate(rows, 1):
        r['seq'] = str(i)
    rows[-1]['health'].update(lastWrittenSeq=str(len(rows)-1), written=str(len(rows)-1))
    domain = {'caseId': 'T09.Variable120', 'runId': 'test', 'completed': True,
              'outcomeVerdict': 'Pass', 'assertions': [{'passed': True}],
              'failures': [], 'cleanupErrors': [], 'evidenceErrors': []}
    return rows, domain


def main():
    passed = []
    with tempfile.TemporaryDirectory(prefix='v1-reader-') as directory:
        root = Path(directory); trace = root/'session.jsonl'

        def judge(rows, domain):
            trace.write_text(''.join(json.dumps(r)+'\n' for r in rows), encoding='utf-8')
            return checks.evaluate(domain, trace)

        rows, domain = sample()
        assert judge(rows, domain)['verdict'] == 'Pass'; passed.append('healthy evidence')
        bad = copy.deepcopy(rows); bad[3]['values'][2]['integer'] = 3
        assert judge(bad, domain)['process'] == 'Fail'; passed.append('wrong transition despite domain Pass')
        assert judge(rows[:-1], domain)['verdict'] == 'Inconclusive'; passed.append('missing footer')
        assert judge(rows[:4]+rows[5:], domain)['verdict'] == 'Inconclusive'; passed.append('sequence gap')
        bad = copy.deepcopy(rows); bad[0]['session']['categories'] = 'CastCommit'
        assert judge(bad, domain)['verdict'] == 'Inconclusive'; passed.append('category omission')
        bad = copy.deepcopy(rows); bad[-1]['health']['dropped'] = '1'
        assert judge(bad, domain)['verdict'] == 'Inconclusive'; passed.append('loss health')
        bad = copy.deepcopy(rows); bad[3]['values'][0]['known'] = False
        assert judge(bad, domain)['verdict'] == 'Inconclusive'; passed.append('unknown value')
        failed = dict(domain, failures=['independently observed HP mismatch'], outcomeVerdict='Fail')
        r = judge(rows[:-1], failed)
        assert r['verdict'] == r['outcome'] == 'Fail' and r['process'] == 'Inconclusive'
        passed.append('known FAIL survives missing evidence')
        assert judge(rows, dict(domain, completed=False, outcomeVerdict='Incomplete'))['verdict'] == 'Inconclusive'
        passed.append('incomplete domain')
        assert judge(rows, dict(domain, cleanupErrors=['cleanup failed']))['verdict'] == 'Inconclusive'
        passed.append('cleanup error cannot pass')
        assert judge(rows, dict(domain, evidenceErrors=['save failed']))['verdict'] == 'Inconclusive'
        passed.append('evidence error cannot pass')
        # Verify the actual command-line exit boundary independently of evaluate().
        domain_path = root/'domain.json'; output = root/'result.json'
        command = [sys.executable, str(Path(checks.__file__)), '--domain', str(domain_path),
                   '--expected', 'T09.Variable120', '--trace', str(trace), '--output', str(output)]
        for expected_exit, ds, rs in [(0,domain,rows),(1,failed,rows[:-1]),(2,domain,rows[:-1])]:
            judge(rs, ds); domain_path.write_text(json.dumps(ds), encoding='utf-8')
            proc = subprocess.run(command, capture_output=True, text=True)
            assert proc.returncode == expected_exit, proc.stdout+proc.stderr
            assert json.loads(output.read_text())['verdict'] == {0:'Pass',1:'Fail',2:'Inconclusive'}[expected_exit]
            passed.append('CLI exit '+str(expected_exit))
        # An output path whose parent is a file must not hide an already known FAIL.
        domain_path.write_text(json.dumps(failed), encoding='utf-8')
        proc = subprocess.run(command[:-1]+[str(output/'blocked.json')], capture_output=True, text=True)
        assert proc.returncode == 1; passed.append('output failure preserves FAIL exit')
    print(json.dumps({'passed': len(passed), 'checks': passed}, indent=2))


if __name__ == '__main__':
    main()
