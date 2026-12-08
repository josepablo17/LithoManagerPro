import { RefreshCcw, Search, Upload } from 'lucide-react'
import { useCallback, useEffect, useMemo, useState } from 'react'
import { Alert } from '../../../components/ui/Alert.jsx'
import { Badge } from '../../../components/ui/Badge.jsx'
import { Button } from '../../../components/ui/Button.jsx'
import styles from '../../../app/Page.module.css'
import documentStyles from '../pages/DocumentsPage.module.css'
import { getEmployeeRecordCompleteness } from '../services/documentService.js'
import { expiringSoonDays } from '../documentExpiration.js'

/**
 * Required-document compliance per active employee: which required types
 * are missing, expired or about to expire. "Cargar faltante" opens the
 * upload form with the employee and the first missing type preselected.
 */
export function EmployeeRecordsPanel({
  accessToken,
  refreshKey,
  onUploadMissing,
}) {
  const [records, setRecords] = useState([])
  const [isLoading, setIsLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [searchTerm, setSearchTerm] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [onlyIncomplete, setOnlyIncomplete] = useState(true)

  const loadRecords = useCallback(async ({ signal } = {}) => {
    setIsLoading(true)
    setLoadError('')

    try {
      // Everything is loaded once and filtered on the client, so the
      // summary always reflects the whole company.
      const result = await getEmployeeRecordCompleteness({
        accessToken,
        signal,
      })

      setRecords(result)
    } catch (error) {
      if (error.name !== 'AbortError') {
        setLoadError(error.message)
      }
    } finally {
      if (!signal?.aborted) {
        setIsLoading(false)
      }
    }
  }, [accessToken])

  useEffect(() => {
    const controller = new AbortController()
    const timeoutId = window.setTimeout(() => {
      loadRecords({ signal: controller.signal })
    }, 0)

    return () => {
      window.clearTimeout(timeoutId)
      controller.abort()
    }
  }, [loadRecords, refreshKey])

  const departments = useMemo(() => {
    const byId = new Map()

    records.forEach((record) => {
      if (record.departmentId) {
        byId.set(record.departmentId, record.departmentName)
      }
    })

    return [...byId.entries()]
      .map(([id, name]) => ({ id, name }))
      .sort((left, right) => left.name.localeCompare(right.name, 'es'))
  }, [records])

  const summary = useMemo(() => ({
    total: records.length,
    complete: records.filter((record) => record.isComplete).length,
    incomplete: records.filter((record) => !record.isComplete).length,
    expiringSoon: records.filter(
      (record) => record.expiringSoonDocumentTypes.length > 0,
    ).length,
  }), [records])

  const visibleRecords = useMemo(() => {
    const term = searchTerm.trim().toLocaleLowerCase('es')

    return records.filter((record) => {
      if (onlyIncomplete && record.isComplete) {
        return false
      }

      if (departmentId && String(record.departmentId) !== departmentId) {
        return false
      }

      if (!term) {
        return true
      }

      return [
        `${record.firstName} ${record.lastName}`,
        record.identificationNumber,
      ].some((value) => value?.toLocaleLowerCase('es').includes(term))
    })
  }, [departmentId, onlyIncomplete, records, searchTerm])

  return (
    <>
      <div className={documentStyles.recordsSummaryBar}>
        <RecordsSummaryItem label="Empleados activos" value={summary.total} />
        <RecordsSummaryItem label="Expedientes completos" value={summary.complete} />
        <RecordsSummaryItem
          label="Expedientes incompletos"
          value={summary.incomplete}
          tone={summary.incomplete > 0 ? 'danger' : null}
        />
        <RecordsSummaryItem
          label={`Con vencimientos en ${expiringSoonDays} días`}
          value={summary.expiringSoon}
          tone={summary.expiringSoon > 0 ? 'warning' : null}
        />
      </div>

      {loadError ? <Alert variant="error">{loadError}</Alert> : null}

      <div className={styles.toolbar}>
        <div className={documentStyles.toolbarGroup}>
          <div className={documentStyles.searchBox}>
            <Search
              className={documentStyles.searchIcon}
              size={18}
              aria-hidden="true"
            />
            <input
              className={documentStyles.searchInput}
              type="search"
              placeholder="Buscar empleado"
              aria-label="Buscar empleado"
              maxLength={150}
              value={searchTerm}
              onChange={(event) => setSearchTerm(event.target.value)}
            />
          </div>

          <select
            className={styles.select}
            aria-label="Filtrar por departamento"
            value={departmentId}
            onChange={(event) => setDepartmentId(event.target.value)}
          >
            <option value="">Todos los departamentos</option>
            {departments.map((department) => (
              <option key={department.id} value={department.id}>
                {department.name}
              </option>
            ))}
          </select>

          <label className={documentStyles.checkboxLabel}>
            <input
              type="checkbox"
              checked={onlyIncomplete}
              onChange={(event) => setOnlyIncomplete(event.target.checked)}
            />
            Solo incompletos
          </label>
        </div>

        <Button
          variant="secondary"
          disabled={isLoading}
          onClick={() => loadRecords()}
        >
          <RefreshCcw size={18} aria-hidden="true" />
          Actualizar
        </Button>
      </div>

      <div className={styles.tableShell}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th>Empleado</th>
              <th>Departamento</th>
              <th>Requeridos al día</th>
              <th>Pendientes</th>
              <th aria-label="Acciones" />
            </tr>
          </thead>
          <tbody>
            {isLoading ? (
              <tr>
                <td colSpan="5" className={documentStyles.loadingCell}>
                  Cargando expedientes
                </td>
              </tr>
            ) : null}

            {!isLoading && visibleRecords.length === 0 ? (
              <tr>
                <td colSpan="5" className={documentStyles.emptyCell}>
                  {onlyIncomplete && records.length > 0 && summary.incomplete === 0
                    ? 'Todos los expedientes están completos'
                    : 'No hay expedientes para mostrar'}
                </td>
              </tr>
            ) : null}

            {!isLoading
              ? visibleRecords.map((record) => (
                <RecordRow
                  key={record.employeeId}
                  record={record}
                  onUploadMissing={onUploadMissing}
                />
              ))
              : null}
          </tbody>
        </table>
      </div>
    </>
  )
}

function RecordRow({ record, onUploadMissing }) {
  const fullName = `${record.firstName} ${record.lastName}`
  const pending = [
    ...record.missingDocumentTypes.map((name) => ({ name, label: 'Falta', variant: 'danger' })),
    ...record.expiredDocumentTypes.map((name) => ({ name, label: 'Vencido', variant: 'danger' })),
    ...record.expiringSoonDocumentTypes.map((name) => ({ name, label: 'Vence pronto', variant: 'warning' })),
  ]

  return (
    <tr>
      <td>
        <div className={documentStyles.employeeCell}>
          <strong>{fullName}</strong>
          <span>{record.identificationNumber}</span>
        </div>
      </td>
      <td>{record.departmentName ?? 'Sin departamento'}</td>
      <td>
        <div className={documentStyles.complianceCell}>
          <Badge variant={record.isComplete ? 'success' : 'danger'}>
            {record.isComplete ? 'Completo' : 'Incompleto'}
          </Badge>
          <span>
            {record.compliantCount} de {record.requiredCount}
          </span>
        </div>
      </td>
      <td>
        {pending.length > 0 ? (
          <ul className={documentStyles.pendingList}>
            {pending.map((item) => (
              <li key={`${item.label}-${item.name}`}>
                <Badge variant={item.variant}>{item.label}</Badge>
                <span>{item.name}</span>
              </li>
            ))}
          </ul>
        ) : (
          <span className={documentStyles.muted}>Sin pendientes</span>
        )}
      </td>
      <td>
        {record.missingDocumentTypeIds.length > 0 ? (
          <Button
            variant="secondary"
            aria-label={`Cargar faltante de ${fullName}`}
            onClick={() => onUploadMissing({
              employeeId: record.employeeId,
              documentTypeId: record.missingDocumentTypeIds[0],
            })}
          >
            <Upload size={16} aria-hidden="true" />
            Cargar faltante
          </Button>
        ) : null}
      </td>
    </tr>
  )
}

function RecordsSummaryItem({ label, value, tone = null }) {
  const className = [
    documentStyles.summaryItem,
    tone ? documentStyles[`summary_${tone}`] : null,
  ].filter(Boolean).join(' ')

  return (
    <div className={className}>
      <span>{label}</span>
      <strong>{value}</strong>
    </div>
  )
}
