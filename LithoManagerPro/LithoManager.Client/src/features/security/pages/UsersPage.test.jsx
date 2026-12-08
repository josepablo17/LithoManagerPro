import {
  render,
  screen,
  within,
} from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, vi } from 'vitest'
import { getEmployees } from '../../humanResources/services/employeeService.js'
import { AuthContext } from '../hooks/authContext.js'
import {
  createUser,
  getAssignableRoles,
  getUsers,
  resetUserPassword,
  setUserStatus,
} from '../services/userAdministrationService.js'
import { UsersPage } from './UsersPage.jsx'

vi.mock('../services/userAdministrationService.js', () => ({
  changeUserRole: vi.fn(),
  createUser: vi.fn(),
  getAssignableRoles: vi.fn(),
  getUsers: vi.fn(),
  resetUserPassword: vi.fn(),
  setUserStatus: vi.fn(),
}))

vi.mock('../../humanResources/services/employeeService.js', () => ({
  getEmployees: vi.fn(),
}))

describe('UsersPage', () => {
  beforeEach(() => {
    vi.clearAllMocks()

    getUsers.mockResolvedValue([
      account({ userId: 1, emailAddress: 'admin@lithomanager.local', roleCode: 'SuperAdministrator' }),
      account({ userId: 2, emailAddress: 'ana@lithomanager.local', roleCode: 'Employee', employeeName: 'Ana Rojas', requiresPasswordChange: true }),
      account({ userId: 3, emailAddress: 'rrhh@lithomanager.local', roleCode: 'HumanResourcesAdministrator' }),
    ])
    getAssignableRoles.mockResolvedValue({
      roleCodes: ['SuperAdministrator', 'HumanResourcesAdministrator', 'HumanResourcesStaff', 'Employee'],
    })
    getEmployees.mockResolvedValue([
      { employeeId: 7, firstName: 'Luis', lastName: 'Mora', userId: null },
      { employeeId: 8, firstName: 'Ana', lastName: 'Rojas', userId: 2 },
    ])
  })

  it('does not load anything for roles that cannot administer users', () => {
    renderPage({ userId: 9, roleCode: 'HumanResourcesStaff' })

    expect(screen.getByText(/solo los administradores/i)).toBeInTheDocument()
    expect(getUsers).not.toHaveBeenCalled()
  })

  it('lists accounts and hides actions on the signed-in account', async () => {
    renderPage({ userId: 1, roleCode: 'SuperAdministrator' })

    const ownRow = (await screen.findByText('admin@lithomanager.local')).closest('tr')

    expect(within(ownRow).getByText('Tu cuenta')).toBeInTheDocument()
    expect(within(ownRow).queryByRole('button')).not.toBeInTheDocument()

    const anaRow = screen.getByText('ana@lithomanager.local').closest('tr')

    expect(within(anaRow).getByText('Empleado')).toBeInTheDocument()
    expect(within(anaRow).getByText('Contraseña temporal')).toBeInTheDocument()
    expect(within(anaRow).getByRole('button', { name: /desactivar/i })).toBeInTheDocument()
  })

  it('lets an HR administrator manage only regular accounts', async () => {
    getAssignableRoles.mockResolvedValue({ roleCodes: ['HumanResourcesStaff', 'Employee'] })

    renderPage({ userId: 3, roleCode: 'HumanResourcesAdministrator' })

    const adminRow = (await screen.findByText('admin@lithomanager.local')).closest('tr')
    const anaRow = screen.getByText('ana@lithomanager.local').closest('tr')

    expect(within(adminRow).queryByRole('button')).not.toBeInTheDocument()
    expect(await within(anaRow).findByRole('button', { name: /rol/i })).toBeInTheDocument()
  })

  it('creates a user and shows the temporary password once', async () => {
    const user = userEvent.setup()

    createUser.mockResolvedValue({
      user: account({
        userId: 4,
        emailAddress: 'luis@lithomanager.local',
        temporaryPasswordExpiresAtUtc: '2026-11-30T15:00:00Z',
      }),
      temporaryPassword: 'Xk7#mPq2vR9!tYw4',
    })

    renderPage({ userId: 1, roleCode: 'SuperAdministrator' })

    await user.click(await screen.findByRole('button', { name: /nuevo usuario/i }))

    const dialog = screen.getByRole('dialog', { name: /nuevo usuario/i })

    // Only employees without an account can be linked.
    const employeeSelect = within(dialog).getByLabelText(/empleado vinculado/i)
    expect(within(employeeSelect).getByText('Luis Mora')).toBeInTheDocument()
    expect(within(employeeSelect).queryByText('Ana Rojas')).not.toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Correo'), 'luis@lithomanager.local')
    await user.selectOptions(employeeSelect, '7')
    await user.click(within(dialog).getByRole('button', { name: /crear usuario/i }))

    expect(createUser).toHaveBeenCalledWith(
      expect.objectContaining({
        emailAddress: 'luis@lithomanager.local',
        roleCode: 'Employee',
        employeeId: 7,
      }),
    )

    const passwordDialog = await screen.findByRole('dialog', { name: /contraseña temporal/i })

    expect(within(passwordDialog).getByLabelText('Contraseña temporal')).toHaveTextContent('Xk7#mPq2vR9!tYw4')
    expect(within(passwordDialog).getByText(/no se vuelve a mostrar/i)).toBeInTheDocument()
  })

  it('rejects an invalid email before calling the API', async () => {
    const user = userEvent.setup()

    renderPage({ userId: 1, roleCode: 'SuperAdministrator' })

    await user.click(await screen.findByRole('button', { name: /nuevo usuario/i }))

    const dialog = screen.getByRole('dialog', { name: /nuevo usuario/i })

    await user.type(within(dialog).getByLabelText('Correo'), 'luis')
    await user.click(within(dialog).getByRole('button', { name: /crear usuario/i }))

    expect(within(dialog).getByText(/correo válido/i)).toBeInTheDocument()
    expect(createUser).not.toHaveBeenCalled()
  })

  it('deactivates an account after confirmation', async () => {
    const user = userEvent.setup()

    setUserStatus.mockResolvedValue(account({ userId: 2, isActive: false }))

    renderPage({ userId: 1, roleCode: 'SuperAdministrator' })

    await user.click(await screen.findByRole('button', { name: /desactivar ana@lithomanager.local/i }))

    const dialog = screen.getByRole('dialog', { name: /desactivar usuario/i })

    expect(within(dialog).getByText(/sesiones abiertas se cerrarán/i)).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: /^desactivar$/i }))

    expect(setUserStatus).toHaveBeenCalledWith(
      expect.objectContaining({ userId: 2, isActive: false, expectedRowVersion: 'AAAAAAAAAAE=' }),
    )
    expect(await screen.findByText(/fue desactivado/i)).toBeInTheDocument()
  })

  it('resets a password and shows the new temporary password', async () => {
    const user = userEvent.setup()

    resetUserPassword.mockResolvedValue({
      user: account({ userId: 2, emailAddress: 'ana@lithomanager.local' }),
      temporaryPassword: 'Nw3$abcDEF7?ghJk',
    })

    renderPage({ userId: 1, roleCode: 'SuperAdministrator' })

    await user.click(await screen.findByRole('button', { name: /restablecer contraseña de ana/i }))
    await user.click(screen.getByRole('button', { name: /generar contraseña temporal/i }))

    expect(resetUserPassword).toHaveBeenCalledWith(expect.objectContaining({ userId: 2 }))

    const passwordDialog = await screen.findByRole('dialog', { name: /contraseña temporal/i })

    expect(within(passwordDialog).getByLabelText('Contraseña temporal')).toHaveTextContent('Nw3$abcDEF7?ghJk')
  })
})

function renderPage(currentUser) {
  return render(
    <AuthContext.Provider value={{ accessToken: 'fake-access-token', user: currentUser }}>
      <UsersPage />
    </AuthContext.Provider>,
  )
}

function account(overrides) {
  return {
    userId: 1,
    emailAddress: 'user@lithomanager.local',
    roleCode: 'Employee',
    roleDisplayName: 'Employee',
    isActive: true,
    requiresPasswordChange: false,
    temporaryPasswordExpiresAtUtc: null,
    isLockedOut: false,
    lockoutEndAtUtc: null,
    lastLoginAtUtc: null,
    createdAtUtc: '2026-11-01T12:00:00Z',
    employeeId: null,
    employeeName: null,
    rowVersion: 'AAAAAAAAAAE=',
    ...overrides,
  }
}
