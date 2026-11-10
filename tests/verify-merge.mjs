// Start the merged API, then run:
// node tests/verify-merge.mjs http://127.0.0.1:5146 [http://127.0.0.1:5147]
// The optional second API must run the unmodified dev branch.
import assert from 'node:assert/strict'

const [current = 'http://127.0.0.1:5146', reference] = process.argv.slice(2)
async function post(base, endpoint, body) {
  const response = await fetch(`${base}/api/${endpoint}`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  })
  assert.equal(response.status, 200, `${endpoint}: ${await response.clone().text()}`)
  return response.json()
}
const samples = await (await fetch(`${current}/api/samples`)).json()
const withoutTiming = ({ elapsedMs, ...result }) => result

if (reference) {
  const originals = await (await fetch(`${reference}/api/samples`)).json()
  for (const sample of originals) {
    assert.deepEqual(samples.find(s => s.id === sample.id)?.problem, sample.problem)
    for (const [endpoint, options] of [
      ['solve', { solver: 'dp' }],
      ['solve', { solver: 'ga' }],
      ['solve', { solver: 'bruteforce' }],
      ['solve/dp/trace', { timeStep: 0.5 }],
      ['solve/ga/trace', { populationSize: 60, generations: 100, seed: 1 }],
      ['solve/ga/trace', { populationSize: 16, generations: 8, seed: 42 }],
    ]) {
      const body = { problem: sample.problem, speedStepKmh: 10, ...options }
      const expected = await post(reference, endpoint, body)
      const actual = await post(current, endpoint, body)
      assert.deepEqual(withoutTiming(actual), withoutTiming(expected), `${sample.id}: ${endpoint}`)
    }
    console.log(`dev parity: ${sample.id} (routes, trajectories, DP/GA traces)`)
  }
}

for (const id of ['test1', 'b90', 'dp-ga-visible']) {
  const problem = samples.find(s => s.id === id).problem
  for (const options of [
    { timeStep: 0.1, populationSize: 60, generations: 100, seed: 1 },
    { timeStep: 1, populationSize: 16, generations: 8, seed: 42 },
  ]) {
    const body = { problem, speedStepKmh: 2, experiments: 20, phaseShift: 10, ...options }
    const mc = (await post(current, 'solve/monte-carlo', body)).monteCarlo
    assert.equal(mc.comparisons.length, 2)
    for (const comparison of mc.comparisons) {
      const standalone = await post(current, `solve/${comparison.solver}/trace`, body)
      assert.deepEqual(comparison.route, standalone.route, `${id}: ${comparison.solver} settings`)
      assert.deepEqual(comparison.trajectory, standalone.trajectory)
      if (!comparison.route) {
        assert.equal(comparison.statistics, null)
        assert.equal(comparison.experiments.length, 0)
        continue
      }
      assert.equal(comparison.experiments.length, body.experiments)
      const speeds = comparison.route.segments.map(s => s.speed)
      const replay = await post(current, 'solve/monte-carlo/experiment', {
        ...body, speeds, seed: mc.seed, experiment: 1,
      })
      const summary = comparison.experiments[0]
      assert.equal(replay.invalidSegment, summary.invalidSegment)
      if (replay.route) {
        assert.equal(replay.route.stops, summary.stops)
        assert.equal(replay.route.time, summary.time)
        assert.equal(replay.route.segments.some((s, i) => s.stopped && !comparison.route.segments[i].stopped), summary.newStops)
      }
      const zeroShift = await post(current, 'solve/monte-carlo/experiment', {
        ...body, phaseShift: 0, speeds, seed: mc.seed, experiment: 1,
      })
      assert.deepEqual(zeroShift.route, standalone.route)
      assert.deepEqual(zeroShift.trajectory, standalone.trajectory)
    }
  }
  console.log(`Monte Carlo parity and replay: ${id} (default and custom settings)`)
}
console.log('All integration checks passed.')
