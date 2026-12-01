import type { MonteCarloResponse } from './api'
import { fmt } from './units'

function describe(c: MonteCarloResponse['monteCarlo']) {
  switch (c.scenario) {
    case 'clock_noise': return `сдвиг фаз каждого светофора — нормальный шум часов с σ = ${fmt(c.phaseShift)} с`
    case 'phase_spoofing': return 'у одного случайного светофора сдвиг подменён на 3…10 с в случайную сторону'
    case 'stale_data': return 'сдвиг фаз каждого светофора случаен в пределах цикла (данные устарели)'
    default: return `сдвиги фаз случайны в пределах ±${fmt(c.phaseShift)} с`
  }
}

export function MonteCarloView({ comparison: c }: { comparison: MonteCarloResponse['monteCarlo'] }) {
  const value = (n: number | null | undefined, unit = '', scale = 1) => n == null ? 'нет данных' : `${fmt(n * scale, 2)}${unit}`
  return <div className="panel node-details">
    <h3>Монте-Карло — сравнение ДП и ГА</h3>
    <p className="muted note">Оба маршрута рассчитаны автоматически. Для каждого выполнено {c.experiments} экспериментов с одинаковыми искажениями расписания: {describe(c)}. Скорости каждого маршрута фиксированы. Циклы и длительности зелёного не меняются. В экспериментах светофор горит зелёным целиком (запас δ — только решение планировщика).</p>
    <p className="muted note">На графике одновременно показаны ДП и ГА для условий, выбранных в подробной таблице. Итоги сверху относятся к {c.displayedSolver === 'dp' ? 'ДП' : c.displayedSolver === 'ga' ? 'ГА' : '(не найден)'} при номинальных фазах.</p>
    <table className="dp-children">
      <thead><tr><th>Показатель</th>{c.comparisons.map(x => <th key={x.solver}>{x.solver === 'dp' ? 'ДП' : 'ГА'}</th>)}</tr></thead>
      <tbody>
        <tr><td>Исходный маршрут</td>{c.comparisons.map(x => <td key={x.solver}>{x.route ? 'найден' : 'не найден; эксперименты не выполнялись'}</td>)}</tr>
        <tr><td>Энергия исходного маршрута, кДж</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.route?.energy, '', 0.001)}</td>)}</tr>
        <tr><td>Исходное время, с</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.route?.time)}</td>)}</tr>
        <tr><td>Скорости по участкам, км/ч</td>{c.comparisons.map(x => <td key={x.solver}>{x.route ? x.route.segments.map(s => fmt(s.speed * 3.6, 0)).join(' · ') : 'нет данных'}</td>)}</tr>
        <tr><td>Выполнено экспериментов</td>{c.comparisons.map(x => <td key={x.solver}>{x.statistics?.experiments ?? 0}</td>)}</tr>
        <tr><td>Физически допустимых</td>{c.comparisons.map(x => <td key={x.solver}>{x.statistics?.validExperiments ?? 'нет данных'}</td>)}</tr>
        <tr><td>Не хватает пути для манёвра</td>{c.comparisons.map(x => <td key={x.solver}>{x.statistics ? `${x.statistics.invalidExperiments} (${fmt(100 * x.statistics.invalidExperiments / c.experiments, 2)}%)` : 'нет данных'}</td>)}</tr>
        <tr><td>Хотя бы одна остановка</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.stopProbability, '%', 100)}</td>)}</tr>
        <tr><td>Превышение Tmax</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.overTimeProbability, '%', 100)}</td>)}</tr>
        <tr><td>Среднее число остановок</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.meanStops)}</td>)}</tr>
        <tr><td>Среднее время, с</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.meanTime)}</td>)}</tr>
        <tr><td>95-й процентиль времени, с</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.percentile95)}</td>)}</tr>
        <tr><td title="Остановка на светофоре, где исходный маршрут проезжал без остановки; доля от всех экспериментов">Неожиданный красный</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.risk.newStopRate, '%', 100)}</td>)}</tr>
        <tr><td>Энергия, кДж: среднее / P95</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.risk.meanEnergyFact, '', 0.001)} / {value(x.statistics?.risk.p95EnergyFact, '', 0.001)}</td>)}</tr>
        <tr><td title="Энергия эксперимента минус энергия исходного маршрута">ΔE, кДж: среднее / P95</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.risk.meanDeltaEnergy, '', 0.001)} / {value(x.statistics?.risk.p95DeltaEnergy, '', 0.001)}</td>)}</tr>
        <tr><td title="Время эксперимента минус время исходного маршрута">ΔT, с: среднее / P95</td>{c.comparisons.map(x => <td key={x.solver}>{value(x.statistics?.risk.meanDeltaTime)} / {value(x.statistics?.risk.p95DeltaTime)}</td>)}</tr>
      </tbody>
    </table>
    <p className="muted note">Вероятности остановки и превышения Tmax, средние значения и процентили рассчитаны отдельно по физически допустимым прогонам каждого маршрута; доля неожиданных красных — от всех экспериментов. Если маршруты совпадают, совпадут и результаты проверки. Начальное значение генератора: {c.seed}.</p>
  </div>
}
