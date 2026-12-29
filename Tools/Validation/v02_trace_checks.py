"""V1 test-specific JSONL assertions; no Unity dependency or execution control.

Exit 0: both axes pass. 1: independently established FAIL (even with missing
evidence). 2: incomplete/inconclusive, cleanup or evidence error. Expectations
are fixed per scenario, not inferred from the trace being checked.
"""
import argparse
import json
from pathlib import Path


class MissingEvidence(Exception):
    pass


def value(row, name):
    item = next((v for v in row.get('values', []) if v['name'] == name), None)
    if not item or not item.get('known') or not item.get('valid'):
        raise MissingEvidence('missing/invalid value: ' + name)
    return item[item['kind']]


def events(rows, name):
    return [r for r in rows if r['eventName'] == name]


def damage_results(rows):
    # Historical sessions retain one DamageApplied per hit.
    return events(rows, 'DamageBatchApplied') or events(rows, 'DamageApplied')


def validate_damage_batches(rows):
    from collections import defaultdict
    groups = defaultdict(lambda: defaultdict(list))
    names = {'DamageQueued', 'DamageCalculated', 'DamageContribution', 'DamageBatchApplied', 'DamageDiscarded'}
    if not any(r['eventName'] in names - {'DamageCalculated'} for r in rows):
        return
    require(not events(rows, 'DamageApplied'), 'mixed immediate and batch damage')
    for r in rows:
        if r['eventName'] in names:
            groups[value(r, 'batchId')][r['eventName']].append(r)
    priority = {'CurrentPercent': 0, 'Fixed': 1, 'Normal': 1, 'MaxPercent': 2, 'LostPercent': 3}
    for group in groups.values():
        queued = group['DamageQueued']
        require(bool(queued), 'batch without receipt')
        end = group['DamageBatchApplied'] + group['DamageDiscarded']
        count(end, 1, 'one terminal per batch')
        terminal = end[0]
        tick = int(queued[0]['tick'])
        require(all(int(r['tick']) == tick and int(r['seq']) < int(terminal['seq'])
                    and r['clockId'] == terminal['clockId'] for r in queued), 'receipt clock/order')
        if group['DamageDiscarded']:
            require(not group['DamageContribution'] and not group['DamageCalculated']
                    and terminal['reason'], 'discarded batch changed state')
            continue
        require(int(terminal['tick']) == tick + 1 and int(value(terminal,'receivedTick')) == tick,
                'damage must apply on next tick')
        require(all(value(q,'statsId') == value(terminal,'statsId') for q in queued), 'different receiver')
        require(len(queued) == value(terminal,'count'), 'batch count')
        hits = group['DamageContribution']
        count(hits, len(queued), 'contributions')
        seqs = [int(value(q,'sequence')) for q in queued]
        require(seqs == sorted(set(seqs)), 'duplicate or unordered receipt')
        expected = sorted(queued, key=lambda q: priority[value(q,'type')])
        calculations = group['DamageCalculated']
        count(calculations, sum(h['reason']=='Calculated' for h in hits), 'valid calculations')
        by_sequence = {value(c,'sequence'): c for c in calculations}
        hp, shield, special = [value(terminal,k+'Before') for k in ('hp','shield','special')]
        total = excess = 0
        for order,(q,h) in enumerate(zip(expected,hits),1):
            seq = value(q,'sequence')
            require(h['clockId'] == terminal['clockId'] and h['links']['damageId'] == q['links']['damageId'], 'contribution identity')
            require(value(h,'sequence') == seq and value(h,'order') == order, 'unstable damage priority')
            require(int(h['tick']) == tick + 1 and int(q['seq']) < int(h['seq']) < int(terminal['seq']), 'contribution order')
            amount = value(h,'amount')
            require(amount >= 0 and value(h,'hpBefore') == hp, 'invalid virtual HP')
            if h['reason'] == 'Calculated':
                c = by_sequence[seq]
                require(c['clockId'] == terminal['clockId'] and c['links']['damageId'] == q['links']['damageId'], 'calculation identity')
                require(value(c,'damageAfterMitigation') == amount and int(c['tick']) == tick + 1
                        and int(q['seq']) < int(c['seq']) < int(h['seq']), 'calculation mismatch')
            else:
                require(h['reason']=='InvalidDamage' and amount==0 and seq not in by_sequence, 'invalid hit contributed')
            total += amount
            for key, available in [('special',special), ('shield',shield), ('loss',hp)]:
                used = min(available,amount)
                require(value(h,key)==used, 'incorrect absorption '+key)
                amount -= used
            special -= value(h,'special')
            shield -= value(h,'shield')
            hp -= value(h,'loss')
            require(value(h,'excess')==amount, 'hit excess mismatch')
            excess += amount
        require([hp,shield,special]==[value(terminal,k+'After') for k in ('hp','shield','special')], 'batch final state')
        require(total==int(value(terminal,'total')) and excess==int(value(terminal,'excess')), 'batch totals')
        require(value(terminal,'deadAfter') == (value(terminal,'hpBefore') > 0 and hp == 0), 'death transition')


def check_damage_batch(rows):
    applied = events(rows,'DamageBatchApplied')
    count(applied, 6, 'application fixtures')
    require([(int(value(r,'total')), value(r,'hpAfter'), int(value(r,'excess'))) for r in applied] ==
            [(300,0,200), (100,0,0), (9,91,0), (48,52,0), (1,51,0), (4294967294,0,4294967243)],
            'death, reentry, reset and wide totals')
    require([r['reason'] for r in events(rows,'DamageDiscarded')] == ['Reset','SessionReleased'], 'discard reasons')


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def count(rows, expected, label):
    if len(rows) < expected:
        raise MissingEvidence(f'{label}: expected {expected}, found {len(rows)}')
    require(len(rows) == expected, f'{label}: extra events {len(rows)} != {expected}')


def healthy(rows):
    if not rows or rows[0]['eventName'] != 'SessionStarted' or rows[-1]['eventName'] != 'SessionEnded':
        raise MissingEvidence('session start/footer absent')
    header, footer = rows[0], rows[-1]
    if header['session']['categories'] != 'All' or header['session']['actorFilter']:
        raise MissingEvidence('required categories or unfiltered coverage not established')
    seq = [int(r['seq']) for r in rows]
    if seq != list(range(1, len(rows)+1)) or any(r['sessionId'] != header['sessionId'] for r in rows):
        raise MissingEvidence('sequence gap/duplicate or mixed sessions')
    if any(r.get('truncated') or r.get('configEpoch') != 1 for r in rows):
        raise MissingEvidence('truncation or coverage configuration changed')
    h = footer['health']
    if int(h.get('lastWrittenSeq') or 0) != int(footer['seq'])-1 or int(h.get('written') or 0) != len(rows)-1:
        raise MissingEvidence('footer counts do not establish complete preceding records')
    if footer['phase'] != 'drained' or h['incomplete'] or any(int(h.get(k) or 0) for k in
            ('dropped', 'encodeFailed', 'outputFailed', 'wrongThread', 'identityOverflow', 'filtered')):
        raise MissingEvidence('unhealthy or filtered session')


def scope(rows, domain):
    markers = [r for r in rows if r['category'] == 'Scenario' and r['eventName'] in ('ScenarioStarted', 'ScenarioEnded')
               and value(r, 'runId') == domain['runId'] and value(r, 'testId') == domain['caseId']]
    count(markers, 2, 'scenario markers')
    if [r['eventName'] for r in markers] != ['ScenarioStarted', 'ScenarioEnded']:
        raise MissingEvidence('scenario boundary order')
    return [r for r in rows if int(markers[0]['seq']) < int(r['seq']) < int(markers[1]['seq'])]


def spatial(rows):
    commits = events(rows, 'CastCommitted'); count(commits, 30, 'three modes x ten roots')
    starts = events(rows, 'ExecutionStarted'); count(starts, 30, 'executions')
    require(len({r['links']['commandId'] for r in commits}) == 30, 'duplicate root identity')
    for c in commits:
        require(value(c, 'manaBefore')-value(c, 'manaAfter') == 10, 'root cost')
        executions = [r for r in starts if r['links']['commandId'] == c['links']['commandId']]
        count(executions, 1, 'execution per root')
        x = executions[0]
        require(x['links']['rootId'] == c['links']['rootId'], 'root causal identity')
        require(x['clockId'] == c['clockId'] and int(x['tick']) == int(c['tick'])+120, 'exact delay boundary')
    prepared = events(rows, 'SpatialPrepared'); count(prepared, 30, 'spatial preparations')
    for i, r in enumerate(prepared):
        mode, cycle = divmod(i, 10)
        expected = (1, 1) if mode == 1 else (20+cycle, 3)
        require(abs(value(r, 'origin.x')-(4+cycle)) < .001 and abs(value(r, 'origin.y')-2) < .001,
                'Origin differs from execution-time caster position')
        require(abs(value(r, 'destination.x')-expected[0]) < .001 and abs(value(r, 'destination.y')-expected[1]) < .001,
                'Entity live/Position fixed destination mismatch')
        roots = [p for p in events(rows, 'TargetPrepared') if p['phase'] == 'root' and p['links']['commandId'] == r['links']['commandId']]
        count(roots, 1, 'prepared Target per command')
        if mode != 1:
            require(roots[0]['links']['targetId'] == r['links']['targetId'], 'Target identity replaced before spatial preparation')


def buff(rows):
    changed = events(rows, 'BuffContributionChanged'); released = events(rows, 'BuffReleased')
    count(changed, 7*20*17, 'seven Buff fixtures, total-based updates')
    count(released, 7*20*4, 'owned release count')
    handles = {}
    for r in changed:
        handle = value(r, 'contributionId'); state = r['links']['stateId']
        require(bool(handle) and bool(state), 'Buff state/contribution identity')
        require(handles.get(handle, state) == state, 'contribution crossed state ownership')
        handles[handle] = state
        require(1 <= value(r, 'total') <= 3, 'total exceeds configured cap')
    released_handles = [value(r, 'contributionId') for r in released]
    require(len(set(released_handles)) == len(released_handles), 'same contribution released twice')
    require(set(handles) == set(released_handles), 'acquisition/release imbalance')
    requests = events(rows, 'StackRequested'); count(requests, 7*20*18, 'all Buff requests')
    mutations = events(rows, 'StackChanged')+events(rows, 'StackEnded')
    totals = {(0,1):1, (1,1):2, (0,2):2, (2,1):3, (3,1):3, (3,-1):2, (2,-2147483648):0}
    for q in requests:
        matches = [r for r in mutations if r['links']['requestId'] == q['links']['requestId']]
        count(matches, 1, 'Buff mutation per request')
        r = matches[0]; before, amount = value(r, 'before'), value(q, 'amount')
        require((before, amount) in totals, 'unexpected Buff request precondition')
        require(value(r, 'requested') == amount and value(r, 'after') == totals[before, amount] and
                value(r, 'appliedDelta') == totals[before, amount]-before, 'Buff requested/actual quantity contract')


def cc(rows):
    changes = events(rows, 'CCContributionChanged'); count(changes, 4*20*13, 'CC transitions')
    by_handle = {}
    for r in changes:
        by_handle.setdefault(value(r, 'contributionId'), []).append(r)
        if value(r, 'action') == 'refresh':
            require(value(r, 'movementBefore') == value(r, 'movementAfter') and
                    value(r, 'attackBefore') == value(r, 'attackAfter'), 'refresh duplicated CC restriction')
    count(list(by_handle), 4*20*2, 'independent CC contribution lifetimes')
    for group in by_handle.values():
        require(len({(r['links']['ownerId'], r['links']['stateId']) for r in group}) == 1,
                'CC handle crossed owner/state boundary')
        actions = [value(r, 'action') for r in group]
        require(actions.count('acquire') == 1 and actions.count('release') == 1 and
                actions[0] == 'acquire' and actions[-1] == 'release', 'CC lifetime ownership')
        # owned* is the owner's aggregate, not this handle's isolated count.
        for kind in ('Movement', 'Attack'):
            require(value(group[0], 'owned'+kind+'After')-value(group[0], 'owned'+kind+'Before') ==
                    value(group[-1], 'owned'+kind+'Before')-value(group[-1], 'owned'+kind+'After'),
                    'CC release differs from acquired contribution')
    last_by_owner = {}
    for r in changes:
        last_by_owner[r['links']['ownerId']] = r
    require(all(value(r, 'ownedMovementAfter') == value(r, 'ownedAttackAfter') == 0
                for r in last_by_owner.values()), 'owner retained CC after all lifetimes ended')


def trigger(rows, retry=False):
    n = 1 if retry else 60
    consumed = events(rows, 'TriggerConsumed'); count(consumed, n, 'trigger consumptions')
    starts = events(rows, 'ExecutionStarted'); count(starts, n, 'direct executions')
    count(events(rows, 'TriggerExecutionFinished'), n, 'trigger completions')
    require(not events(rows, 'CastCommitted'), 'StackDirect entered root cost contract')
    for attempt in events(rows, 'TriggerAttempt'):
        prepared = [r for r in events(rows, 'TriggerPrepared') if value(r, 'attemptId') == value(attempt, 'attemptId')]
        count(prepared, 1, 'preparation per trigger attempt')
        p = prepared[0]
        cs = [r for r in consumed if value(r, 'attemptId') == value(attempt, 'attemptId')]
        count(cs, 0 if p['phase'] == 'rejected' else 1, 'consumption after preparation decision')
        if p['phase'] == 'rejected':
            require(value(p, 'retained'), 'preparation failure consumed state')
        else:
            require(int(attempt['seq']) < int(p['seq']) < int(cs[0]['seq']), 'preparation/consumption order')
    for r in consumed:
        effect = value(r, 'preparedEffectId')
        xs = [x for x in starts if x['links']['effectId'] == effect]; count(xs, 1, 'prepared effect execution')
        require(int(r['seq']) < int(xs[0]['seq']), 'execution before consumption commit')
        require(xs[0]['links']['rootId'] == value(r, 'newRootId'), 'direct root link')
    if retry:
        count(events(rows, 'TriggerAttempt'), 3, 'failed, retried, later failed attempt')
        require(int(consumed[0]['tick']) == 299 and value(consumed[0], 'payload') == 3, 'retry snapshot')
        require(sum(r['phase'] == 'rejected' for r in events(rows, 'SpatialPrepared')) == 2, 'two preparation failures')
    else:
        require([value(r, 'payload') for r in consumed] == [3, 3, 5]*20, 'payload accumulation/overshoot')
        require(len({r['links']['stateId'] for r in consumed}) == 60, 'new accumulation cycle reused old lifetime')


def variable(rows):
    changes = events(rows, 'StackChanged')
    if not changes:
        raise MissingEvidence('Variable transitions absent')
    for r in changes:
        require(0 <= value(r, 'after') <= 3, 'Variable cap')
    # Domain assertions independently check 119/120, 239/240, 419/420 and reservations.
    expected = [(0, 0, 1, 1), (120, 1, 1, 2), (240, 2, 1, 3),
                (241, 3, 0, 3), (300, 3, -3, 0), (420, 0, 1, 1), (421, 1, 3, 3)]
    count(changes, len(expected), 'Variable explicit and periodic transitions')
    actual = [(int(r['tick']), value(r, 'before'), value(r, 'requested'), value(r, 'after')) for r in changes]
    require(actual == expected, 'Variable Tick/quantity transition matrix')
    require(all(value(r, 'appliedDelta') == value(r, 'after')-value(r, 'before') for r in changes), 'Variable applied delta')


def damage(rows):
    expected = [100, 80, 60, 15, 15, 15, 100, 0, 80, 81, 70, 80, 90, 100, 100]
    applied = damage_results(rows); count(applied, len(expected), 'actual damage applications')
    commits = events(rows, 'CastCommitted'); count(commits, len(expected), 'damage roots')
    starts = events(rows, 'ExecutionStarted'); count(starts, len(expected), 'DamageMechanism executions')
    for row, loss in zip(applied, expected):
        require(value(row, 'hpBefore')-value(row, 'hpAfter') == loss, 'independent HP delta matrix')
        require(any(x['links']['effectId'] == row['links']['effectId'] for x in starts), 'damage effect identity')
    require(all(value(c, 'manaBefore')-value(c, 'manaAfter') == 10 for c in commits), 'damage root cost')
    require(len({r['links']['damageId'] for r in applied}) == len(expected), 'duplicate damage application')
    calculations = events(rows, 'DamageCalculated'); count(calculations, 15, 'damage calculations')
    products = [1, .8, .6, .15, .075, 0, None, .1, .8, .81, .7, .8, .9, 1, 1]
    for row, loss, product in zip(applied, expected, products):
        matches = [r for r in calculations if r['links']['damageId'] == row['links']['damageId']]
        count(matches, 1, 'calculation per HP application')
        math = matches[0]
        require(value(math, 'damageAfterMitigation') == loss and int(math['seq']) < int(row['seq']), 'calculated/applied damage boundary')
        require(value(math, 'fixedBypass') == (product is None), 'Fixed bypass policy')
        if product is not None:
            require(value(math, 'afterInteger') == loss, 'Normal integer conversion')
            require(abs(value(math, 'drProduct')-product) < 1e-10 and
                    abs(value(math, 'drClamped')-max(.15, product)) < 1e-10, 'independent DR product/floor matrix')


def cast_boundaries(rows):
    commits = events(rows, 'CastCommitted')
    if not commits:
        raise MissingEvidence('no committed roots')
    require(len({c['links']['commandId'] for c in commits}) == len(commits), 'duplicate root commit')
    for c in commits:
        command = c['links']['commandId']
        admissions = [a for a in events(rows, 'CastAdmission') if a['links']['commandId'] == command]
        count(admissions, 1, 'admission per committed root')
        require(value(c, 'manaBefore')-value(c, 'manaAfter') == value(admissions[0], 'requestedCost'), 'committed cost differs from admission')
        require(int(admissions[0]['seq']) < int(c['seq']), 'commit before admission')
        transitions = [r for r in events(rows, 'CommitTransition') if r['links']['commandId'] == command]
        if not transitions:
            raise MissingEvidence('root terminal transition absent')
        require(all(not value(r, 'refund') and not value(r, 'pendingAfter') for r in transitions), 'refund or Pending residue')
        starts = [r for r in events(rows, 'ExecutionStarted') if r['links']['commandId'] == command]
        require(len(starts) <= 1, 'root re-executed')
        cancelled = [r for r in transitions if value(r, 'to') == 'Cancelled']
        if cancelled:
            require(not starts and len(cancelled) == 1, 'cancelled root executed or cancelled twice')
        require(value(transitions[-1], 'to') in ('Cancelled', 'ExecutionReturned', 'DispatchAborted', 'ExecutionException'), 'root did not terminate')
        for x in starts:
            require(x['links']['rootId'] == c['links']['rootId'] and int(c['seq']) < int(x['seq']), 'root execution causal order')


def requests(rows, physical=False):
    cast_boundaries(rows)
    queued = events(rows, 'CastRequestQueued')
    count(queued, 17 if physical else 22, 'all input requests')
    commits = events(rows, 'CastCommitted'); count(commits, 5 if physical else 8, 'accepted roots')
    count(events(rows, 'ExecutionStarted'), 5, 'expected executions')
    rejected = events(rows, 'CastRejected')
    count(rejected, 12 if physical else 14, 'rejections')
    for q in queued:
        root = q['links']['rootId']
        terminal = [r for r in commits+rejected if r['links']['rootId'] == root]
        count(terminal, 1, 'request admission or rejection')
        if terminal[0]['eventName'] == 'CastRejected':
            require(not any(x['links']['rootId'] == root for x in events(rows, 'ExecutionStarted')), 'rejected request executed')


def cancellation(rows, play=False):
    cast_boundaries(rows)
    cancelled = [r for r in events(rows, 'CommitTransition') if value(r, 'to') == 'Cancelled']
    if not cancelled:
        raise MissingEvidence('no cancellation evidence')
    if play:
        # E1 fixture-created effects retain their own lifetime; natural lifecycle is V2.
        starts, ends = events(rows, 'EffectStarted'), events(rows, 'EffectEnded')
        if len(starts) < 2 or len(ends) < 2:
            raise MissingEvidence('Area/Projectile lifetime evidence absent')
        for start in starts:
            effect = start['links']['effectId']
            matching = [r for r in ends if r['links']['effectId'] == effect]
            count(matching, 1, 'independent effect termination')
            require(int(start['seq']) < int(matching[0]['seq']), 'effect ended before start')


def receipts(rows):
    cast_boundaries(rows)
    admitted = [r for r in events(rows, 'SwitchSelected') if r['phase'] == 'admitted']
    executing = [r for r in events(rows, 'SwitchSelected') if r['phase'] == 'executing']
    paid = [r for r in events(rows, 'ConsumptionChanged') if r['phase'] == 'committed']
    count(admitted, 7, 'all Switch admissions including standalone cancellation')
    count(executing, 6, 'all executing Switch branches')
    require([value(r, 'capturedAmount') for r in admitted] == [3,3,3,3,3,3,0], 'Switch capture matrix')
    for i, a in enumerate(admitted):
        count([r for r in executing if r['links']['commandId'] == a['links']['commandId']],
              0 if i == 3 else 1, 'cancelled standalone or single Switch execution')
    count(paid, 3, 'paid receipts including child and standalone command')
    require(len({r['links']['receiptId'] for r in paid}) == 3, 'receipt paid more than once')
    for r in paid:
        require(any(a['links']['receiptId'] == r['links']['receiptId'] and a['links']['commandId'] == r['links']['commandId'] for a in admitted), 'receipt has no selected command')
    for x in executing:
        candidates = [a for a in admitted if a['links']['commandId'] == x['links']['commandId']]
        count(candidates, 1, 'one admitted branch per execution')
        a = candidates[0]
        require(value(a, 'capturedAmount') == value(x, 'capturedAmount') and value(a, 'branchType') == value(x, 'branchType'), 'captured Switch branch changed')
    for c in events(rows, 'ChainRequested'):
        require(not any(r['links']['commandId'] == c['links']['commandId'] for r in events(rows, 'CastCommitted')), 'child charged root cost')


def check_projectile_cc(rows, shots=220, cycles=20, duration=180):
    starts = events(rows, 'EffectStarted'); count(starts, shots, 'physical Projectile instances')
    ends = events(rows, 'EffectEnded'); count(ends, shots, 'single Projectile completion')
    chains = events(rows, 'ChainRequested'); count(chains, shots, 'onHit chains')
    requests = events(rows, 'StackRequested'); count(requests, shots, 'received CC requests')
    effect_ids = {r['links']['effectId'] for r in starts}
    require(all(r['links']['causedByEffectId'] in effect_ids for r in chains), 'hit chain has foreign effect parent')
    for start in starts:
        effect = start['links']['effectId']
        finish = [r for r in ends if r['links']['effectId'] == effect]; count(finish, 1, 'effect ends once')
        require(finish[0]['reason'] == 'TargetHit', 'Projectile ended without actual target hit')
        chain = [r for r in chains if r['links']['causedByEffectId'] == effect]; count(chain, 1, 'causal hit chain')
        follow = [r for r in requests if r['links']['commandId'] == chain[0]['links']['commandId']]
        count(follow, 1, 'hit chain reaches exactly one Stack request')
        require(int(start['seq']) < int(chain[0]['seq']) < int(follow[0]['seq']), 'Projectile/Chain/Stack causal order')
    changed = events(rows, 'StackChanged'); count(changed, shots, 'CC applied changes')
    ended = events(rows, 'StackEnded'); count(ended, cycles*2, 'two Key lifetimes per cycle')
    for end in ended:
        state = end['links']['stateId']; updates = [r for r in changed if r['links']['stateId'] == state]
        if not updates: raise MissingEvidence('CC state origin missing')
        require(int(end['tick']) == int(updates[-1]['tick'])+duration, 'CC expiry not measured from final application')
        cs = [r for r in events(rows, 'CCContributionChanged') if r['links']['stateId'] == state]
        require(sum(value(r,'action')=='acquire' for r in cs)==1 and sum(value(r,'action')=='release' for r in cs)==1, 'same Key duplicated/missed contribution')
        require(value(cs[0],'action')=='acquire' and value(cs[-1],'action')=='release', 'CC contribution lifetime order')
        for r in cs:
            if value(r,'action')=='refresh':
                require(value(r,'movementBefore')==value(r,'movementAfter') and value(r,'attackBefore')==value(r,'attackAfter'), 'refresh added restriction')
    counts = {name:sum(value(r,'applierName')==name for r in requests) for name in ('CasterEnemy1','CasterEnemy2')}
    require(counts == {'CasterEnemy1':shots-cycles,'CasterEnemy2':cycles}, 'independent named caster request counts')


def check_enemy_trigger(rows):
    requests=events(rows,'StackRequested');count(requests,30,'natural temporary Trigger requests')
    require(all(value(r,'source')=='TemporaryTrigger' and value(r,'amount')==value(r,'payload')==1 for r in requests),'temporary request quantity and source')
    changes=events(rows,'StackChanged');count(changes,30,'processed temporary requests')
    require([int(r['tick']) for r in changes]==[60*i+1 for i in range(1,31)],'natural queue phase and Tick cadence')
    consumed=events(rows,'TriggerConsumed');count(consumed,10,'one trigger per three requests')
    count(events(rows,'ExecutionStarted'),10,'direct Damage executions')
    count(damage_results(rows),10,'ten actual HP changes')
    require(not events(rows,'CastCommitted'),'temporary Trigger charged root cost')
    for i,(c,d) in enumerate(zip(consumed,damage_results(rows))):
        if d['eventName'] == 'DamageBatchApplied':
            require(int(d['tick']) == int(c['tick'])+1, 'trigger consumption precedes actual damage by one tick')
        require(value(c,'payload')==3 and c['links']['stateId'] and int(c['seq'])<int(d['seq']),'payload captured before direct damage')
        require(value(d,'hpBefore')==1000-3*i and value(d,'hpAfter')==997-3*i,'independent cumulative self damage')
        require(d['links']['effectId']==value(c,'preparedEffectId'),'consumed Trigger effect reaches actual damage')


def check_ai_damage_policy(rows, mode):
    choice=events(rows,'AIChoice');count(choice,1,'one natural AI decision')
    commits=events(rows,'CastCommitted');count(commits,1,'one AI root commit');cast_boundaries(rows)
    c=commits[0];target=choice[0]['links']['targetId']
    require(bool(target) and c['links']['rootId']==choice[0]['links']['rootId'],'AI choice root identity')
    prepared=events(rows,'TargetPrepared');count(prepared,1,'explicit Target preparation')
    require(prepared[0]['links']['targetId']==target,'explicit target replaced')
    decisions=events(rows,'DamageDecision');applied=damage_results(rows)
    invalid=mode in ('Disable','Destroy')
    count(decisions,0 if invalid else 1,'damage policy evaluation')
    count(applied,1 if mode=='Allow' else 0,'permitted damage application')
    if not invalid:
        require(decisions[0]['links']['targetId']==target and value(decisions[0],'policy')=='AllowEnemyDamage' and value(decisions[0],'allowed')==(mode=='Allow'),'selected identity and receiver policy')
    if mode=='Allow':
        require(value(applied[0],'hpBefore')==1000 and value(applied[0],'hpAfter')==900,'allowed damage HP')
    if invalid:
        count(events(rows,'ExecutionStarted'),0,'invalid target cannot execute')
        require(any(value(t,'to')=='DispatchAborted' for t in events(rows,'CommitTransition')),'lost target did not abort dispatch')


def check_effect_chains(rows, mode):
    starts=events(rows,'EffectStarted');ends=events(rows,'EffectEnded');count(starts,1,'concurrent Projectile');count(ends,1,'single Projectile completion')
    require(starts[0]['links']['effectId']==ends[0]['links']['effectId'],'effect instance lifetime identity')
    hit=mode in ('Hit','CasterCC')
    require(ends[0]['reason']==('TargetHit' if hit else 'TimeExpired' if mode=='Miss' else 'TargetLost'),'classified exit cause')
    buffs=events(rows,'BuffContributionChanged');count(buffs,1 if hit else 0,'onHit Buff application')
    commits=events(rows,'CastCommitted');count(commits,1,'concurrent Switch root');cast_boundaries(rows)
    require(value(commits[0],'manaBefore')==100 and value(commits[0],'manaAfter')==90,'one concurrent root cost')
    paid=[r for r in events(rows,'ConsumptionChanged') if r['phase']=='committed'];count(paid,1,'Switch receipt payment')
    children=[r for r in events(rows,'ChainRequested') if r['links']['causedByEffectId']==starts[0]['links']['effectId']]
    count(children,2 if hit else 1,'hit and classified completion chains')
    for child in children:
        count([x for x in events(rows,'ExecutionStarted') if x['links']['commandId']==child['links']['commandId']],1,'one execution per published effect chain')
    if mode=='CasterCC':
        acquired=[r for r in events(rows,'CCContributionChanged') if value(r,'action')=='acquire'];count(acquired,1,'caster CC during flight')
        require(int(acquired[0]['seq'])<int(ends[0]['seq']),'CC applied only after Projectile already ended')


def check_lifetime_cleanup(rows):
    cast_boundaries(rows);count(events(rows,'CastCommitted'),2,'two cancelled pending casts')
    require(all(value(r,'to')=='Cancelled' for r in events(rows,'CommitTransition')),'disabled/destroyed owner executed pending root')
    names=[r for r in events(rows,'EntityObserved') if value(r,'name')=='LifetimeOwner']
    if not names: raise MissingEvidence('lifetime owner identity missing')
    owner=names[0]['links']['ownerId']
    destroyed=[r for r in events(rows,'EntityLifecycle') if r['links']['ownerId']==owner and r['phase']=='destroyed'];count(destroyed,1,'natural OnDestroy')
    after=[r for r in rows if int(r['seq'])>int(destroyed[0]['seq'])]
    require(not any(r['links']['ownerId']==owner for r in events(after,'StackChanged')),'destroyed owner gained state')
    rejected=[r for r in events(after,'StackRejected') if r['reason']=='OwnerDisposed']
    if not rejected: raise MissingEvidence('late request rejection missing')
    cc=events(rows,'CCContributionChanged');count(cc,4,'two CC acquisition/release pairs')
    require(sum(value(r,'action')=='acquire' for r in cc)==sum(value(r,'action')=='release' for r in cc)==2,'CC cleanup imbalance')
    count(events(rows,'BuffReleased'),3,'two owner Buff releases plus independent owner final cleanup')
    require(any(r['phase']=='discarded' for r in events(rows,'ConsumptionChanged')),'open receipt not discarded at owner disposal')


def check_asset_smoke(rows):
    # Definition/Spec GUIDs are independently recorded by Unity's AssetDatabase in smoke-assets.txt.
    if not events(rows,'BuffContributionChanged') or not events(rows,'TriggerConsumed'):
        raise MissingEvidence('serialized Buff/Trigger graph was not observed')
    count(events(rows,'TriggerConsumed'),1,'serialized Trigger->Dummy->Buff')
    paid=[r for r in events(rows,'ConsumptionChanged') if r['phase']=='committed'];count(paid,2,'serialized consuming and nested Switch receipts')
    count(damage_results(rows),1,'serialized DR with real Normal damage')
    damage=damage_results(rows)[0];require(value(damage,'hpBefore')==1000 and value(damage,'hpAfter')==920,'asset-backed DR actual HP')
    count(events(rows,'EffectStarted'),1,'actual serialized Projectile prefab instance')
    # The real serialized asset uses TowardsCursor (Position), not an Entity Target.
    # Hitting the opposing entity is EnemyHit; TargetHit belongs to the Entity-target fixture.
    ends=events(rows,'EffectEnded');count(ends,1,'asset Projectile completion');require(ends[0]['reason']=='EnemyHit','cursor asset projectile did not collide with enemy')
    cc=[r for r in events(rows,'CCContributionChanged') if value(r,'action')=='acquire'];count(cc,1,'serialized Projectile CC acquired once')
    cast_boundaries(rows)


def check_trigger_retry_asset(rows):
    """Actual serialized slots -> StackMechanism -> queue; not direct fixture ApplyStack."""
    cast_boundaries(rows)
    commits = events(rows, 'CastCommitted'); count(commits, 4, 'two +3 and two zero slots')
    starts = events(rows, 'ExecutionStarted'); count(starts, 6, 'four slots plus one direct Dummy and its Buff child')
    requests = events(rows, 'StackRequested'); count(requests, 5, 'four slot requests plus one Buff request')
    attempts = events(rows, 'TriggerAttempt'); count(attempts, 3, 'two failed preparations and one requested retry')
    prepared = events(rows, 'TriggerPrepared'); count(prepared, 3, 'preparation decisions')
    consumed = events(rows, 'TriggerConsumed'); count(consumed, 1, 'one successful retry consumes once')
    count(events(rows, 'TriggerExecutionFinished'), 1, 'one direct completion')
    for c in commits:
        require(value(c, 'manaBefore') == value(c, 'manaAfter') == 100, 'serialized zero-cost resource contract')
        xs = [x for x in starts if x['links']['commandId'] == c['links']['commandId']]; count(xs, 1, 'slot execution')
        qs = [q for q in requests if q['links']['commandId'] == c['links']['commandId']]; count(qs, 1, 'slot reaches Stack queue')
        q = qs[0]
        require(q['links']['rootId'] == c['links']['rootId'] and q['links']['effectId'] == xs[0]['links']['effectId'], 'slot/queue causal link')
        require(int(xs[0]['seq']) < int(q['seq']) and q['phase'] == 'queued' and value(q, 'source') == 'StackMechanism', 'real StackMechanism queue boundary')
        require(value(q, 'amount') == (3 if value(c, 'slot') == 'Skill1' else 0), 'serialized slot quantity changed')
    for a, p in zip(attempts, prepared):
        require(value(a, 'attemptId') == value(p, 'attemptId') and a['links']['requestId'] == p['links']['requestId'], 'attempt preparation identity')
        require(int(a['seq']) < int(p['seq']), 'preparation order')
        if p['phase'] == 'rejected':
            require(value(p, 'retained') and p['reason'] == 'UnsupportedDestinationMechanism', 'failure must retain unsupported Dummy destination')
            require(not any(x['links']['effectId'] == value(p, 'preparedEffectId') for x in starts), 'failed preparation executed')
    require([p['phase'] for p in prepared] == ['rejected', 'prepared', 'rejected'], 'unexpected automatic retry or preparation sequence')
    for owner in ('Retry.Success', 'Retry.Expired'):
        qs = [q for q in requests if value(q, 'applierName') == owner and value(q, 'amount') in (3, 0)]
        count(qs, 2, 'one +3 and zero per owner')
        require([value(q, 'amount') for q in qs] == [3, 0] and qs[0]['links']['definitionId'] == qs[1]['links']['definitionId'], 'same cloned Definition across slots')
        changes = [r for r in events(rows, 'StackChanged') if r['links']['definitionId'] == qs[0]['links']['definitionId']]
        if owner == 'Retry.Success':
            count(changes, 2, 'accumulate and zero retry transitions')
            require(changes[0]['links']['stateId'] == changes[1]['links']['stateId'] and value(changes[1], 'appliedDelta') == 0, 'zero retry retains same state without increase')
            c = consumed[0]
            require(c['links']['requestId'] == qs[1]['links']['requestId'] and value(c, 'amount') == 3 and value(c, 'payload') == 0, 'retry consumes original whole state and retained payload')
            require(int(prepared[1]['seq']) < int(c['seq']), 'consume before preparation')
            direct = [x for x in starts if x['links']['effectId'] == value(c, 'preparedEffectId')]; count(direct, 1, 'prepared direct execution')
            require(int(c['seq']) < int(direct[0]['seq']) and direct[0]['links']['rootId'] == value(c, 'newRootId'), 'consume before direct execution with new root')
            require(not any(x['links']['rootId'] == value(c, 'newRootId') for x in commits), 'direct Trigger incorrectly committed root costs')
            child = [x for x in starts if x['links']['parentCommandId'] == direct[0]['links']['commandId']]; count(child, 1, 'one serialized Buff child')
            require(child[0]['links']['causedByEffectId'] == direct[0]['links']['effectId'], 'Buff child cause')
        else:
            count(changes, 1, 'expired state never recreated by zero')
            ended = [e for e in events(rows, 'StackEnded') if e['links']['stateId'] == changes[0]['links']['stateId']]; count(ended, 1, 'natural expiry')
            require(ended[0]['reason'] == 'Expired' and int(ended[0]['tick']) - int(changes[0]['tick']) == 300, 'actual application to expiry is 300 ticks')
            require(int(ended[0]['seq']) < int(qs[1]['seq']) and not any(a['links']['requestId'] == qs[1]['links']['requestId'] for a in attempts), 'zero request after expiry retriggered')
    buffs = events(rows, 'BuffContributionChanged'); count(buffs, 1, 'one actual Buff effect')
    require(value(buffs[0], 'attackBefore') == 100 and value(buffs[0], 'attackAfter') == 110, 'independent Buff result')
    count(events(rows, 'BuffReleased'), 1, 'owned Buff cleanup')


def checkpoint(rows, name):
    return [r for r in events(rows, 'ScenarioSnapshot')
            if any(v['name'] == 'checkpoint' and v.get('text') == name for v in r.get('values', []))]


def check_compound_cycles(rows, cycles=30, death_cycles=(10, 20)):
    starts = checkpoint(rows, 'cycleStart'); ends = checkpoint(rows, 'cycleEnd')
    count(starts, cycles, 'continuous cycle starts'); count(ends, cycles, 'cycle checkpoints')
    require([value(r, 'cycle') for r in starts] == list(range(1, cycles+1)), 'cycle order')
    require(len({r['clockId'] for r in starts}) == 1, 'clock replaced between cycles')
    require(all(int(b['tick'])-int(a['tick']) == 600 for a, b in zip(starts, starts[1:])), '600-tick timeline split or reset')
    count(checkpoint(rows, 'driverDestroy'), len(death_cycles), 'explicit Driver-owned destruction')
    count(checkpoint(rows, 'drained'), 1, 'same-session Drain checkpoint')
    require(int(checkpoint(rows, 'drained')[0]['tick'])-int(ends[-1]['tick']) >= 302, 'Drain duration')
    count(events(rows, 'CastCommitted'), cycles*2+len(death_cycles), 'paid roots only')
    require(all(value(r, 'manaBefore')-value(r, 'manaAfter') == 10 for r in events(rows, 'CastCommitted')), 'root cost ledger')
    cancelled = [r for r in events(rows, 'CommitTransition') if value(r, 'to') == 'Cancelled']
    count(cancelled, cycles+len(death_cycles), 'suppression/death cancels all pending casts')
    require(all(not value(r, 'refund') for r in cancelled), 'cancel refund changed')
    paid = [r for r in events(rows, 'ConsumptionChanged') if r['phase'] == 'committed']
    count(paid, cycles, 'one receipt payment despite nested Switch')
    require(len({r['links']['receiptId'] for r in paid}) == cycles, 'receipt reused across cycles')
    consumed = events(rows, 'TriggerConsumed'); count(consumed, cycles, 'one Trigger each cycle')
    require(all(value(r, 'payload') == value(r, 'amount') == 3 for r in consumed), 'threshold/payload contract')
    generation_cycle = 0
    for i, (begin, end) in enumerate(zip(starts, ends), 1):
        require(int(end['tick'])-int(begin['tick']) == 599, 'cycle end timing')
        part = [r for r in rows if int(begin['seq']) < int(r['seq']) < int(end['seq'])]
        effects = events(part, 'EffectStarted'); finishes = events(part, 'EffectEnded')
        count(effects, 4, 'four real CC projectiles per cycle'); count(finishes, 4, 'all effects ended')
        require(all(r['reason'] == 'TargetHit' for r in finishes), 'CC projectile did not hit intended target')
        for effect in effects:
            links = [r for r in events(part, 'ChainRequested') if r['links']['causedByEffectId'] == effect['links']['effectId']]
            count(links, 1, 'one CC chain per physical hit')
            count([r for r in events(part, 'StackRequested') if r['links']['commandId'] == links[0]['links']['commandId']], 1, 'physical hit reaches Stack queue')
        damage_rows = damage_results(part); count(damage_rows, 3 if i in death_cycles else 2, 'damage ledger per cycle')
        hp = 10000-83*generation_cycle
        require([(value(r, 'hpBefore'), value(r, 'hpAfter')) for r in damage_rows[:2]] == [(hp,hp-3),(hp-3,hp-83)], 'independent Fixed3 + Normal80 HP ledger')
        if i in death_cycles:
            require(value(damage_rows[2], 'hpBefore') == hp-83 and value(damage_rows[2], 'hpAfter') == 0, 'lethal damage generation boundary')
            generation_cycle = 0
        else:
            generation_cycle += 1
    for ended in [r for r in events(rows, 'EntityLifecycle') if r['phase'] == 'destroyed']:
        owner = ended['links']['ownerId']
        require(not any(r['links']['ownerId'] == owner and int(r['seq']) > int(ended['seq']) for r in events(rows,'StackChanged')), 'destroyed owner gained ghost Stack state')
    # Snapshot cooldown is a legacy dictionary-membership flag. Actual DelayId and
    # reservation expiry are checked independently in the domain ledger.


def check_gameplay_session(rows):
    commits = events(rows, 'CastCommitted'); count(commits, 2, 'Player paid cast and live exit Pending')
    require(all(value(r, 'manaBefore') == 100 and value(r, 'manaAfter') == 90 for r in commits), 'fresh session resource oracle')
    count(events(rows, 'CastRejected'), 1, 'empty slot rejection')
    damage_rows = damage_results(rows); count(damage_rows, 1, 'representative actual DR damage')
    require(value(damage_rows[0], 'hpBefore') == 1000 and value(damage_rows[0], 'hpAfter') == 920, 'session DR damage oracle')
    consumed = events(rows, 'TriggerConsumed'); count(consumed, 1, 'representative Trigger consumption')
    require(value(consumed[0], 'payload') == value(consumed[0], 'amount') == 3, 'session trigger capture')
    next_states = [r for r in events(rows,'StackChanged') if r['links']['definitionId'] == consumed[0]['links']['definitionId'] and int(r['seq']) > int(consumed[0]['seq'])]
    count(next_states, 1, 'new accumulation after full consumption')
    require(value(next_states[0],'after') == 1 and next_states[0]['links']['stateId'] != consumed[0]['links']['stateId'], 'Trigger state lifetime reused or quantity changed')
    cc = events(rows, 'CCContributionChanged')
    count([r for r in cc if value(r,'action') == 'acquire'], 3, 'two initial CC Keys plus live exit Key')
    count([r for r in cc if value(r,'action') == 'refresh'], 1, 'same Key refreshed once')
    count([r for r in cc if value(r,'action') == 'release'], 2, 'independent initial CC expiry')
    for r in cc:
        if value(r,'action') == 'refresh':
            require(value(r,'movementBefore') == value(r,'movementAfter') and value(r,'attackBefore') == value(r,'attackAfter'), 'session refresh duplicated restriction')
    snapshots = [r for r in events(rows,'ScenarioSnapshot') if r['phase'] == 'entity']
    count(snapshots, 10, 'five initial and five exit entities')
    for initial in snapshots[:5]:
        require(value(initial,'hp') == 1000 and value(initial,'mana') == 100 and value(initial,'canMove') and value(initial,'canAttack'), 'natural fresh session state')
    final = next(r for r in snapshots[5:] if value(r,'name') == 'DummyEnemy')
    require(value(final,'hp') == 920 and value(final,'mana') == 90 and not value(final,'canMove') and abs(value(final,'dr')-.8)<1e-12, 'live state retained until actual Play exit')


PROFILES = {'Damage.Batch':check_damage_batch, 'T02.Spatial10': spatial, 'T04.BuffTotals20': buff, 'T05.DamageMatrix': damage,
            'T06.CCOwnership20': cc, 'T07.Trigger20': trigger,
            'T08.TriggerRetry300': lambda rows: trigger(rows, True), 'T09.Variable120': variable,
            'T01.Requests': requests, 'T01.Inputs': lambda rows: requests(rows, True),
            'T03.CancellationEdit': cancellation, 'T03.CancellationPlay': lambda rows: cancellation(rows, True),
            'T09.Receipts': receipts}

PROFILES.update({"V2.Projectile."+name:check_projectile_cc for name in ('Rooted','Suppressed','Stunned','Tumbled')})
PROFILES.update({'T12.Compound30':check_compound_cycles, 'T12.CapacityPilot':lambda rows:check_compound_cycles(rows,3,(3,))})
PROFILES['V4.TriggerRetryAsset'] = check_trigger_retry_asset
PROFILES.update({'T13.GameplaySession'+str(i):check_gameplay_session for i in range(1,4)})
PROFILES.update({'V2.NaturalCC':lambda rows:check_projectile_cc(rows,3,1,30), 'V2.EnemySelfDamage10':check_enemy_trigger,
                 'V2.NaturalLifetime':check_lifetime_cleanup,'V2.AssetSmoke':check_asset_smoke})
for _mode in ('Allow','Deny','Disable','Destroy'):
    PROFILES['V2.AI.'+_mode]=lambda rows,mode=_mode:check_ai_damage_policy(rows,mode)
for _mode in ('Hit','Miss','TargetDestroy','CasterCC'):
    PROFILES['V2.Chains.'+_mode]=lambda rows,mode=_mode:check_effect_chains(rows,mode)


def check_window(rows):
    queued = events(rows, 'DamageQueued')
    applied = events(rows, 'DamageBatchApplied')
    count(queued, 2, 'lethal requests')
    count(applied, 2, 'two lethal targets')
    require(len({value(r, 'statsId') for r in applied}) == 2 and
            all(int(r['tick']) == 301 and value(r, 'hpAfter') == 0 for r in applied), '301 deaths')
    committed = events(rows, 'CastCommitted')
    count(committed, 1, 'single accepted cast')
    cast = committed[0]
    require(int(cast['tick']) == 300 and int(value(cast, 'dueTick')) == 301 and
            value(cast, 'manaAfter') == 90 and int(queued[-1]['seq']) < int(cast['seq']), 'cast after lethal receipt')
    for name in ('CommitTransition', 'CastRejected'):
        matches = events(rows, name)
        count(matches, 1, name)
        r = matches[0]
        require(int(r['tick']) == 301 and r['reason'] == 'CasterDead' and
                int(applied[-1]['seq']) < int(r['seq']), '301 cancellation and rejection after both batches')
    require(not events(rows, 'ExecutionStarted'), 'dead caster dispatched')
    require(max((int(r['tick']) for r in events(rows, 'AIChoice')), default=-1) == 300,
            'AI acts at 300 and stops before 301')


def check_stress(rows):
    count(events(rows, 'DamageQueued'), 6144, 'queued hits')
    applied = events(rows, 'DamageBatchApplied')
    count(applied, 96, 'three rounds')
    targets = {value(r, 'statsId') for r in applied}
    count(targets, 32, 'distinct targets')
    for tick in range(1, 4):
        batch = [r for r in applied if int(r['tick']) == tick]
        require({value(r, 'statsId') for r in batch} == targets and
                all(value(r, 'count') == 64 and value(r, 'hpAfter') == 10000-64*tick for r in batch),
                'target totals per round')


PROFILES.update({'Damage.Window': check_window, 'Damage.Stress': check_stress})


def check_bodies(rows):
    applied = events(rows, 'DamageBatchApplied')
    count(applied, 2, 'player and summon')
    require(len({value(r, 'statsId') for r in applied}) == 2 and
            len({int(r['tick']) for r in applied}) == 1 and
            all(value(r, 'hpBefore') == 1000 and value(r, 'hpAfter') == 0 for r in applied),
            'same-tick player and summon death')


def check_flight(rows):
    applied = events(rows, 'DamageBatchApplied')
    count(applied, 2, 'source and target')
    end = events(rows, 'EffectEnded')
    count(end, 1, 'projectile end')
    a, b = applied
    require(value(a, 'statsId') != value(b, 'statsId') and value(a, 'hpAfter') == 0 and
            value(b, 'hpAfter') == 900 and end[0]['reason'] == 'TargetHit' and
            int(a['tick']) < int(end[0]['tick']) < int(value(b, 'receivedTick')),
            'projectile impact after source death, then child receipt')


def check_overlap(rows):
    applied = events(rows, 'DamageBatchApplied')
    count(applied, 1, 'area and direct share one application')
    r = applied[0]
    hits = events(rows, 'EffectHit')
    count(hits, 2, 'area query and its damage child')
    parent, child = hits
    require(value(parent, 'result') == 'Accepted' and child['reason'] == 'Allowed' and
            parent['links']['effectId'] == child['links']['causedByEffectId'] and
            parent['links']['targetId'] == child['links']['targetId'] and
            int(parent['tick']) + 1 == int(child['tick']) == int(value(r, 'receivedTick')),
            'accepted area triggers damage on the same target next tick')
    require(value(r, 'count') == 2 and int(value(r, 'total')) == 140 and
            value(r, 'hpBefore') == 1000 and value(r, 'hpAfter') == 860, 'combined loss')


PROFILES.update({'Damage.Bodies': check_bodies, 'Damage.Flight': check_flight, 'Damage.Overlap': check_overlap})


def evaluate(domain, trace_path):
    result = {'caseId': domain.get('caseId'), 'runId': domain.get('runId'), 'outcome': 'Inconclusive',
              'process': 'Inconclusive', 'errors': [], 'cleanupErrors': domain.get('cleanupErrors', []),
              'evidenceErrors': domain.get('evidenceErrors', []), 'trace': str(trace_path)}
    assertions = domain.get('assertions', [])
    if domain.get('failures') or any(not a['passed'] for a in assertions) or domain.get('outcomeVerdict') == 'Fail':
        result['outcome'] = 'Fail'
    elif domain.get('completed') and assertions and domain.get('outcomeVerdict') == 'Pass':
        result['outcome'] = 'Pass'
    try:
        rows = [json.loads(line) for line in Path(trace_path).read_text(encoding='utf-8-sig').splitlines()]
        healthy(rows)
        scenario = scope(rows, domain)
        validate_damage_batches(scenario)
        PROFILES[domain['caseId']](scenario)
        result['process'] = 'Pass'
    except AssertionError as error:
        result['process'] = 'Fail'; result['errors'].append(str(error))
    except (MissingEvidence, OSError, ValueError, KeyError, TypeError) as error:
        result['errors'].append(str(error))
    result['verdict'] = 'Fail' if 'Fail' in (result['outcome'], result['process']) else (
        'Pass' if result['outcome'] == result['process'] == 'Pass' and not result['cleanupErrors'] and not result['evidenceErrors'] else 'Inconclusive')
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--domain', required=True, type=Path, help='C# V1 domain evidence JSON')
    parser.add_argument('--expected', required=True, choices=PROFILES, help='explicit fixed scenario profile')
    parser.add_argument('--trace', required=True, type=Path, help='closed JSONL session')
    parser.add_argument('--output', required=True, type=Path, help='machine-readable judgment JSON')
    args = parser.parse_args()
    try:
        domain = json.loads(args.domain.read_text(encoding='utf-8-sig'))
        if domain.get('caseId') != args.expected:
            raise ValueError('domain/profile mismatch')
        result = evaluate(domain, args.trace)
    except (OSError, ValueError) as error:
        result = {'verdict': 'Inconclusive', 'errors': [str(error)]}
    try:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    except OSError as error:
        print(json.dumps({'verdict': result['verdict'], 'outputError': str(error)}))
        return 1 if result['verdict'] == 'Fail' else 2
    print(json.dumps(result, ensure_ascii=False))
    return {'Pass': 0, 'Fail': 1, 'Inconclusive': 2}[result['verdict']]


if __name__ == '__main__':
    raise SystemExit(main())
