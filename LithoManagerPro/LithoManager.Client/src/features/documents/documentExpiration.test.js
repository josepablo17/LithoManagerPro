import {
  getExpirationLabel,
  getExpirationState,
  todayInCostaRica,
} from './documentExpiration.js'

describe('documentExpiration', () => {
  const today = '2026-11-29'

  it.each([
    [null, 'NoExpiration', null, 'Sin vencimiento'],
    ['2026-11-28T00:00:00', 'Expired', -1, 'Venció ayer'],
    ['2026-11-19', 'Expired', -10, 'Venció hace 10 días'],
    ['2026-11-29', 'ExpiringSoon', 0, 'Vence hoy'],
    ['2026-11-30', 'ExpiringSoon', 1, 'Vence mañana'],
    ['2026-12-29', 'ExpiringSoon', 30, 'Vence en 30 días'],
    ['2026-12-30', 'Valid', 31, 'Vigente'],
  ])('classifies %s', (expirationDate, status, daysUntil, label) => {
    const state = getExpirationState(expirationDate, today)

    expect(state).toEqual({ status, daysUntil })
    expect(getExpirationLabel(state)).toBe(label)
  })

  it('uses the Costa Rica calendar date, not UTC', () => {
    // 03:00 UTC on Nov 30 is still 21:00 on Nov 29 in Costa Rica.
    expect(todayInCostaRica(new Date('2026-11-30T03:00:00Z'))).toBe('2026-11-29')
  })
})
