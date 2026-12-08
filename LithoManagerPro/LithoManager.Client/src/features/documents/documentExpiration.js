// Same rules as Documents.GetEmployeeDocuments and
// GetEmployeeRecordCompleteness: dates are compared with "today" in Costa
// Rica, and "expiring soon" means within the next 30 days (inclusive).
export const expiringSoonDays = 30

export const expirationFilters = [
  { value: '', label: 'Todo vencimiento' },
  { value: 'Expired', label: 'Vencidos' },
  { value: 'ExpiringSoon', label: `Vencen en ${expiringSoonDays} días` },
  { value: 'Valid', label: 'Vigentes' },
  { value: 'NoExpiration', label: 'Sin vencimiento' },
]

/** Today's date in Costa Rica as YYYY-MM-DD. */
export function todayInCostaRica(now = new Date()) {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: 'America/Costa_Rica',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(now)
}

function toDayNumber(isoDate) {
  return Date.parse(`${String(isoDate).slice(0, 10)}T00:00:00Z`) / 86_400_000
}

/**
 * Classifies a document's expiration date.
 * Returns { status, daysUntil } where status is Expired, ExpiringSoon,
 * Valid or NoExpiration, and daysUntil is negative once expired.
 */
export function getExpirationState(expirationDate, today = todayInCostaRica()) {
  if (!expirationDate) {
    return { status: 'NoExpiration', daysUntil: null }
  }

  const daysUntil = Math.round(toDayNumber(expirationDate) - toDayNumber(today))

  if (daysUntil < 0) {
    return { status: 'Expired', daysUntil }
  }

  if (daysUntil <= expiringSoonDays) {
    return { status: 'ExpiringSoon', daysUntil }
  }

  return { status: 'Valid', daysUntil }
}

export function getExpirationLabel({ status, daysUntil }) {
  if (status === 'Expired') {
    const days = Math.abs(daysUntil)
    return days === 1 ? 'Venció ayer' : `Venció hace ${days} días`
  }

  if (status === 'ExpiringSoon') {
    if (daysUntil === 0) {
      return 'Vence hoy'
    }

    return daysUntil === 1 ? 'Vence mañana' : `Vence en ${daysUntil} días`
  }

  return status === 'Valid' ? 'Vigente' : 'Sin vencimiento'
}

export function getExpirationVariant(status) {
  const variants = {
    Expired: 'danger',
    ExpiringSoon: 'warning',
    Valid: 'success',
    NoExpiration: 'neutral',
  }

  return variants[status] ?? 'neutral'
}
