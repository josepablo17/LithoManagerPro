import { useState } from 'react'
import { Alert } from '../../../components/ui/Alert.jsx'
import { Button } from '../../../components/ui/Button.jsx'
import { TextInput } from '../../../components/ui/TextInput.jsx'
import { changeTemporaryPassword } from '../services/authService.js'
import styles from '../pages/LoginPage.module.css'

// Same rules as the backend PasswordPolicy.
const passwordRules = [
  { label: 'Entre 12 y 128 caracteres', test: (value) => value.length >= 12 && value.length <= 128 },
  { label: 'Una letra mayúscula', test: (value) => /\p{Lu}/u.test(value) },
  { label: 'Una letra minúscula', test: (value) => /\p{Ll}/u.test(value) },
  { label: 'Un número', test: (value) => /\d/.test(value) },
  { label: 'Un símbolo', test: (value) => /[^\p{L}\p{N}\s]/u.test(value) },
  { label: 'Sin espacios al inicio ni al final', test: (value) => value.length > 0 && value.trim() === value },
]

export function ChangeTemporaryPasswordForm({
  emailAddress,
  passwordChangeToken,
  onChanged,
  onCancel,
}) {
  const [newPassword, setNewPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [error, setError] = useState('')
  const [isSaving, setIsSaving] = useState(false)

  const failedRules = passwordRules.filter((rule) => !rule.test(newPassword))

  async function handleSubmit(event) {
    event.preventDefault()
    setError('')

    if (failedRules.length > 0) {
      setError('La contraseña no cumple todos los requisitos.')
      return
    }

    if (newPassword !== confirmPassword) {
      setError('Las contraseñas no coinciden.')
      return
    }

    setIsSaving(true)

    try {
      await changeTemporaryPassword({
        passwordChangeToken,
        newPassword,
        confirmNewPassword: confirmPassword,
      })

      await onChanged(newPassword)
    } catch (requestError) {
      setError(getChangeErrorMessage(requestError))
      setIsSaving(false)
    }
  }

  return (
    <>
      <div className={styles.header}>
        <h1 id="login-title">Crea tu contraseña</h1>
        <p>
          {emailAddress} está usando una contraseña temporal. Antes de
          continuar, define una propia.
        </p>
      </div>

      {error ? <Alert variant="error">{error}</Alert> : null}

      <form className={styles.form} onSubmit={handleSubmit}>
        <TextInput
          id="newPassword"
          label="Nueva contraseña"
          type="password"
          autoComplete="new-password"
          value={newPassword}
          onChange={(event) => setNewPassword(event.target.value)}
          required
        />

        <ul className={styles.rules} aria-label="Requisitos de la contraseña">
          {passwordRules.map((rule) => {
            const isMet = rule.test(newPassword)

            return (
              <li key={rule.label} className={isMet ? styles.ruleMet : styles.rule}>
                {isMet ? '✓' : '•'} {rule.label}
              </li>
            )
          })}
        </ul>

        <TextInput
          id="confirmPassword"
          label="Confirmar contraseña"
          type="password"
          autoComplete="new-password"
          value={confirmPassword}
          onChange={(event) => setConfirmPassword(event.target.value)}
          required
        />

        <Button
          type="submit"
          size="large"
          isLoading={isSaving}
          loadingText="Guardando..."
        >
          Guardar y entrar
        </Button>
        <Button variant="ghost" disabled={isSaving} onClick={onCancel}>
          Volver al inicio de sesión
        </Button>
      </form>
    </>
  )
}

function getChangeErrorMessage(error) {
  const messages = {
    weak_password: 'La contraseña no cumple la política de seguridad.',
    passwords_do_not_match: 'Las contraseñas no coinciden.',
    invalid_token:
      'El tiempo para cambiar la contraseña expiró. Vuelve a iniciar sesión con la contraseña temporal.',
  }

  return messages[error?.errorCode]
    ?? (error?.status === 401
      ? messages.invalid_token
      : 'No pudimos cambiar la contraseña. Inténtalo de nuevo.')
}
