import {
  render,
  screen,
} from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  MemoryRouter,
  Route,
  Routes,
} from 'react-router-dom'
import { beforeEach, vi } from 'vitest'
import { AuthContext } from '../hooks/authContext.js'
import { changeTemporaryPassword } from '../services/authService.js'
import { LoginPage } from './LoginPage.jsx'

vi.mock('../services/authService.js', () => ({
  changeTemporaryPassword: vi.fn(),
}))

const login = vi.fn()

describe('LoginPage with a temporary password', () => {
  beforeEach(() => {
    vi.clearAllMocks()

    login
      .mockResolvedValueOnce({
        requiresPasswordChange: true,
        passwordChangeToken: 'password-change-token',
      })
      .mockResolvedValueOnce({ requiresPasswordChange: false })

    changeTemporaryPassword.mockResolvedValue(null)
  })

  it('asks for a new password, saves it and signs in with it', async () => {
    const user = userEvent.setup()

    renderPage()

    await signInWithTemporaryPassword(user)

    expect(
      screen.getByRole('heading', { name: /crea tu contraseña/i }),
    ).toBeInTheDocument()

    await user.type(screen.getByLabelText(/nueva contraseña/i), 'Nueva#Clave2026')
    await user.type(screen.getByLabelText(/confirmar contraseña/i), 'Nueva#Clave2026')
    await user.click(screen.getByRole('button', { name: /guardar y entrar/i }))

    expect(changeTemporaryPassword).toHaveBeenCalledWith({
      passwordChangeToken: 'password-change-token',
      newPassword: 'Nueva#Clave2026',
      confirmNewPassword: 'Nueva#Clave2026',
    })
    expect(login).toHaveBeenLastCalledWith({
      emailAddress: 'ana@lithomanager.local',
      password: 'Nueva#Clave2026',
    })
    expect(await screen.findByText('Inicio')).toBeInTheDocument()
  })

  it('checks the password policy and the confirmation before calling the API', async () => {
    const user = userEvent.setup()

    renderPage()

    await signInWithTemporaryPassword(user)

    await user.type(screen.getByLabelText(/nueva contraseña/i), 'corta')
    await user.type(screen.getByLabelText(/confirmar contraseña/i), 'corta')
    await user.click(screen.getByRole('button', { name: /guardar y entrar/i }))

    expect(screen.getByText(/no cumple todos los requisitos/i)).toBeInTheDocument()

    await user.clear(screen.getByLabelText(/nueva contraseña/i))
    await user.type(screen.getByLabelText(/nueva contraseña/i), 'Nueva#Clave2026')
    await user.clear(screen.getByLabelText(/confirmar contraseña/i))
    await user.type(screen.getByLabelText(/confirmar contraseña/i), 'Otra#Clave2026')
    await user.click(screen.getByRole('button', { name: /guardar y entrar/i }))

    expect(screen.getByText(/no coinciden/i)).toBeInTheDocument()
    expect(changeTemporaryPassword).not.toHaveBeenCalled()
  })

  it('explains an expired temporary password', async () => {
    const user = userEvent.setup()

    login.mockReset()
    login.mockRejectedValue(
      Object.assign(new Error('Revisa la información'), {
        errorCode: 'temporary_password_expired',
      }),
    )

    renderPage()

    await signInWithTemporaryPassword(user)

    expect(await screen.findByText(/tu contraseña temporal venció/i)).toBeInTheDocument()
  })
})

async function signInWithTemporaryPassword(user) {
  await user.type(screen.getByLabelText(/correo electrónico/i), 'ana@lithomanager.local')
  await user.type(screen.getByLabelText(/^contraseña/i), 'Temp#Clave2026x')
  await user.click(screen.getByRole('button', { name: /ingresar/i }))
}

function renderPage() {
  return render(
    <AuthContext.Provider
      value={{
        login,
        isAuthenticating: false,
        isAuthenticated: false,
        isRestoringSession: false,
      }}
    >
      <MemoryRouter initialEntries={['/login']}>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/" element={<p>Inicio</p>} />
        </Routes>
      </MemoryRouter>
    </AuthContext.Provider>,
  )
}
