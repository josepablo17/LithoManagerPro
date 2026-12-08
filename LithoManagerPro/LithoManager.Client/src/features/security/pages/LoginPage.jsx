import { useState } from 'react'
import {
  Navigate,
  useLocation,
  useNavigate,
} from 'react-router-dom'
import { Alert } from '../../../components/ui/Alert.jsx'
import { Button } from '../../../components/ui/Button.jsx'
import { TextInput } from '../../../components/ui/TextInput.jsx'
import { ChangeTemporaryPasswordForm } from '../components/ChangeTemporaryPasswordForm.jsx'
import { SessionRestoringScreen } from '../components/SessionRestoringScreen.jsx'
import { useAuth } from '../hooks/useAuth.js'
import styles from './LoginPage.module.css'

export function LoginPage() {
  const [emailAddress, setEmailAddress] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [passwordChange, setPasswordChange] = useState(null)
  const {
    login,
    isAuthenticating,
    isAuthenticated,
    isRestoringSession,
  } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()

  const destination = location.state?.from?.pathname ?? '/'

  if (isRestoringSession) {
    return <SessionRestoringScreen />
  }

  if (isAuthenticated) {
    return <Navigate to={destination} replace />
  }

  async function handleSubmit(event) {
    event.preventDefault()
    setError('')

    if (!emailAddress.trim() || !password) {
      setError('Ingresa tu correo y contraseña.')
      return
    }

    try {
      const response = await login({
        emailAddress: emailAddress.trim(),
        password,
      })

      if (response.requiresPasswordChange) {
        setPassword('')
        setPasswordChange({
          emailAddress: emailAddress.trim(),
          passwordChangeToken: response.passwordChangeToken,
        })
        return
      }

      navigate(destination, { replace: true })
    } catch (requestError) {
      setError(
        requestError.errorCode === 'temporary_password_expired'
          ? 'Tu contraseña temporal venció. Pide a un administrador que te genere una nueva.'
          : requestError.message
            || 'No pudimos iniciar sesión. Inténtalo de nuevo.',
      )
    }
  }

  // After the new password is saved, sign in with it so the user goes
  // straight into the app.
  async function handlePasswordChanged(newPassword) {
    const response = await login({
      emailAddress: passwordChange.emailAddress,
      password: newPassword,
    })

    if (!response.requiresPasswordChange) {
      navigate(destination, { replace: true })
    }
  }

  return (
    <main className={styles.page}>
      <section className={styles.panel} aria-labelledby="login-title">
        <div className={styles.brand}>
          <div className={styles.brandMark} aria-hidden="true">
            LM
          </div>
          <div>
            <p>LithoManagerPro</p>
            <span>Administración corporativa</span>
          </div>
        </div>

        {passwordChange ? (
          <ChangeTemporaryPasswordForm
            emailAddress={passwordChange.emailAddress}
            passwordChangeToken={passwordChange.passwordChangeToken}
            onChanged={handlePasswordChanged}
            onCancel={() => {
              setPasswordChange(null)
              setError('')
            }}
          />
        ) : (
          <>
            <div className={styles.header}>
              <h1 id="login-title">Iniciar sesión</h1>
              <p>Accede para administrar departamentos, empleados y operaciones internas.</p>
            </div>

            {error ? <Alert variant="error">{error}</Alert> : null}

            <form className={styles.form} onSubmit={handleSubmit}>
              <TextInput
                id="emailAddress"
                label="Correo electrónico"
                type="email"
                autoComplete="email"
                value={emailAddress}
                onChange={(event) => setEmailAddress(event.target.value)}
                placeholder="empleado@empresa.com"
                required
              />

              <TextInput
                id="password"
                label="Contraseña"
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                required
              />

              <Button
                type="submit"
                size="large"
                isLoading={isAuthenticating}
                loadingText="Ingresando..."
              >
                Ingresar
              </Button>
            </form>
          </>
        )}
      </section>
    </main>
  )
}
