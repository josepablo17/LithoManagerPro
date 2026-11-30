import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, vi } from 'vitest'
import { AuthContext } from '../../security/hooks/authContext.js'
import { DocumentsPage } from './DocumentsPage.jsx'
import {
  getDocumentEmployeeOptions,
  getDocumentTypes,
  getEmployeeDocuments,
  getEmployeeRecordCompleteness,
} from '../services/documentService.js'
import { todayInCostaRica } from '../documentExpiration.js'

vi.mock('../services/documentService.js', () => ({
  createEmployeeDocument: vi.fn(),
  downloadEmployeeDocument: vi.fn(),
  ensureEmployeeRecord: vi.fn(),
  getDocumentEmployeeOptions: vi.fn(),
  getDocumentTypes: vi.fn(),
  getEmployeeDocuments: vi.fn(),
  getEmployeeRecordCompleteness: vi.fn(),
  setEmployeeDocumentStatus: vi.fn(),
  updateEmployeeDocument: vi.fn(),
}))

const documentTypes = [
  { documentTypeId: 1, documentTypeCode: 'EmploymentContract', name: 'Contrato laboral', isRequired: true, defaultIsVisibleToEmployee: true, isActive: true },
  { documentTypeId: 3, documentTypeCode: 'PersonalDataDocument', name: 'Ficha de datos personales', isRequired: true, defaultIsVisibleToEmployee: true, isActive: true },
]

const employeeOptions = [
  { employeeId: 7, identificationNumber: '1-1111-1111', firstName: 'Ana', lastName: 'Mora', departmentId: 3, departmentName: 'Recursos humanos' },
  { employeeId: 8, identificationNumber: '2-2222-2222', firstName: 'Luis', lastName: 'Solís', departmentId: 4, departmentName: 'Producción' },
]

function daysFromToday(days) {
  const date = new Date(`${todayInCostaRica()}T00:00:00Z`)
  date.setUTCDate(date.getUTCDate() + days)
  return `${date.toISOString().slice(0, 10)}T00:00:00`
}

function documentExpiring(id, title, days) {
  return {
    employeeDocumentId: id,
    employeeId: 7,
    identificationNumber: '1-1111-1111',
    firstName: 'Ana',
    lastName: 'Mora',
    departmentName: 'Recursos humanos',
    documentTypeId: 1,
    documentTypeName: 'Contrato laboral',
    title,
    originalFileName: `${id}.pdf`,
    expirationDate: days === null ? null : daysFromToday(days),
    isVisibleToEmployee: true,
    isActive: true,
    createdAtUtc: '2026-08-12T08:00:00Z',
    updatedAtUtc: null,
    rowVersion: 'AAAAAAAAAAA=',
  }
}

const records = [
  {
    employeeId: 7,
    identificationNumber: '1-1111-1111',
    firstName: 'Ana',
    lastName: 'Mora',
    departmentId: 3,
    departmentName: 'Recursos humanos',
    requiredCount: 3,
    compliantCount: 1,
    isComplete: false,
    missingDocumentTypes: ['Ficha de datos personales'],
    missingDocumentTypeIds: [3],
    expiredDocumentTypes: ['Contrato laboral'],
    expiringSoonDocumentTypes: [],
    nextExpirationDate: null,
  },
  {
    employeeId: 8,
    identificationNumber: '2-2222-2222',
    firstName: 'Luis',
    lastName: 'Solís',
    departmentId: 4,
    departmentName: 'Producción',
    requiredCount: 3,
    compliantCount: 3,
    isComplete: true,
    missingDocumentTypes: [],
    missingDocumentTypeIds: [],
    expiredDocumentTypes: [],
    expiringSoonDocumentTypes: ['Copia del documento de identidad'],
    nextExpirationDate: '2026-12-10',
  },
]

describe('DocumentsPage expirations and records', () => {
  beforeEach(() => {
    vi.clearAllMocks()

    getDocumentTypes.mockResolvedValue(documentTypes)
    getDocumentEmployeeOptions.mockResolvedValue(employeeOptions)
    getEmployeeDocuments.mockResolvedValue([
      documentExpiring(10, 'Contrato viejo', -5),
      documentExpiring(11, 'Contrato por vencer', 3),
      documentExpiring(12, 'Contrato vigente', 100),
      documentExpiring(13, 'Contrato indefinido', null),
    ])
    getEmployeeRecordCompleteness.mockResolvedValue(records)
  })

  it('flags expired and expiring documents and filters from the summary', async () => {
    const user = userEvent.setup()

    renderPage()

    const expiredRow = (await screen.findByText('Contrato viejo')).closest('tr')
    expect(within(expiredRow).getByText('Venció hace 5 días')).toBeInTheDocument()

    const soonRow = screen.getByText('Contrato por vencer').closest('tr')
    expect(within(soonRow).getByText('Vence en 3 días')).toBeInTheDocument()

    expect(
      within(screen.getByText('Contrato vigente').closest('tr')).getByText('Vigente'),
    ).toBeInTheDocument()

    const expiredCard = screen.getByRole('button', { name: /vencidos/i })
    expect(expiredCard).toHaveTextContent('1')
    expect(screen.getByRole('button', { name: /vencen en 30 días/i })).toHaveTextContent('1')

    await user.click(expiredCard)

    expect(expiredCard).toHaveAttribute('aria-pressed', 'true')
    expect(getEmployeeDocuments).toHaveBeenLastCalledWith(
      expect.objectContaining({ expirationStatus: 'Expired' }),
    )
  })

  it('lists incomplete records and opens the upload form for the missing type', async () => {
    const user = userEvent.setup()

    renderPage()

    await user.click(await screen.findByRole('tab', { name: 'Expedientes' }))

    const anaRow = (await screen.findByText('Ana Mora')).closest('tr')
    expect(within(anaRow).getByText('Incompleto')).toBeInTheDocument()
    expect(within(anaRow).getByText('1 de 3')).toBeInTheDocument()
    expect(within(anaRow).getByText('Ficha de datos personales')).toBeInTheDocument()
    expect(within(anaRow).getByText('Vencido')).toBeInTheDocument()

    // Complete records are hidden until "Solo incompletos" is unchecked.
    expect(screen.queryByText('Luis Solís')).not.toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: /solo incompletos/i }))
    expect(screen.getByText('Luis Solís')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Cargar faltante de Ana Mora' }))

    const dialog = screen.getByRole('dialog', { name: /cargar documento/i })
    expect(within(dialog).getByRole('combobox', { name: /^empleado/i })).toHaveValue('7')
    expect(within(dialog).getByRole('combobox', { name: /^tipo/i })).toHaveValue('3')
  })
})

function renderPage() {
  return render(
    <AuthContext.Provider
      value={{
        accessToken: 'fake-access-token',
        user: { roleCode: 'SuperAdministrator' },
      }}
    >
      <DocumentsPage />
    </AuthContext.Provider>,
  )
}
