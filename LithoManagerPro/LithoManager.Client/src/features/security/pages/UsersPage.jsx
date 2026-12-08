import {
  Copy,
  KeyRound,
  ShieldCheck,
  UserCheck,
  UserPlus,
  UserX,
} from 'lucide-react'
import {
  useCallback,
  useEffect,
  useMemo,
  useState,
} from 'react'
import { Alert } from '../../../components/ui/Alert.jsx'
import { Badge } from '../../../components/ui/Badge.jsx'
import { Button } from '../../../components/ui/Button.jsx'
import {
  FormActions,
  FormField,
  Modal,
} from '../../../components/ui/Modal.jsx'
import styles from '../../../app/Page.module.css'
import { getEmployees } from '../../humanResources/services/employeeService.js'
import { useAuth } from '../hooks/useAuth.js'
import {
  changeUserRole,
  createUser,
  getAssignableRoles,
  getUsers,
  resetUserPassword,
  setUserStatus,
} from '../services/userAdministrationService.js'
import {
  allRoleCodes,
  formatDateTime,
  getRoleLabel,
  getUserErrorMessage,
  userAdministrationRoles,
} from '../userAdministrationFormat.js'
import usersStyles from './Users.module.css'

/**
 * Account administration. Accounts are only created here, by an
 * administrator: there is no self-registration.
 */
export function UsersPage() {
  const { accessToken, user: currentUser } = useAuth()
  const canAdminister = userAdministrationRoles.has(currentUser?.roleCode)

  if (!canAdminister) {
    return (
      <section className={styles.page}>
        <div className={styles.pageHeader}>
          <div>
            <h1>Usuarios</h1>
          </div>
        </div>
        <Alert variant="warning">
          Solo los administradores pueden gestionar usuarios.
        </Alert>
      </section>
    )
  }

  return (
    <UserAdministration
      accessToken={accessToken}
      currentUserId={currentUser?.userId}
    />
  )
}

function UserAdministration({ accessToken, currentUserId }) {
  const [users, setUsers] = useState([])
  const [assignableRoles, setAssignableRoles] = useState([])
  const [employees, setEmployees] = useState([])
  const [searchTerm, setSearchTerm] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [roleFilter, setRoleFilter] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [isLoading, setIsLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [notice, setNotice] = useState('')
  const [actionError, setActionError] = useState('')
  const [dialog, setDialog] = useState(null)
  const [issuedPassword, setIssuedPassword] = useState(null)

  useEffect(() => {
    const timeoutId = window.setTimeout(() => setDebouncedSearch(searchTerm), 250)

    return () => window.clearTimeout(timeoutId)
  }, [searchTerm])

  const loadUsers = useCallback(async ({ signal } = {}) => {
    setIsLoading(true)
    setLoadError('')

    try {
      setUsers(await getUsers({
        accessToken,
        searchTerm: debouncedSearch,
        roleCode: roleFilter || null,
        isActive: statusFilter === '' ? null : statusFilter === 'active',
        signal,
      }))
    } catch (error) {
      if (error.name !== 'AbortError') {
        setLoadError(error.message)
      }
    } finally {
      if (!signal?.aborted) {
        setIsLoading(false)
      }
    }
  }, [accessToken, debouncedSearch, roleFilter, statusFilter])

  useEffect(() => {
    const controller = new AbortController()
    const timeoutId = window.setTimeout(() => {
      loadUsers({ signal: controller.signal })
    }, 0)

    return () => {
      window.clearTimeout(timeoutId)
      controller.abort()
    }
  }, [loadUsers])

  const loadEmployees = useCallback(async ({ signal } = {}) => {
    try {
      setEmployees(await getEmployees({ accessToken, isActive: true, signal }))
    } catch {
      // Linking an employee is optional; the form works without the list.
    }
  }, [accessToken])

  useEffect(() => {
    const controller = new AbortController()

    const timeoutId = window.setTimeout(() => {
      getAssignableRoles({ accessToken, signal: controller.signal })
        .then((result) => setAssignableRoles(result.roleCodes))
        .catch(() => {})

      loadEmployees({ signal: controller.signal })
    }, 0)

    return () => {
      window.clearTimeout(timeoutId)
      controller.abort()
    }
  }, [accessToken, loadEmployees])

  const employeesWithoutUser = useMemo(
    () => employees.filter((employee) => !employee.userId),
    [employees],
  )

  function canManage(user) {
    return user.userId !== currentUserId
      && assignableRoles.includes(user.roleCode)
  }

  function openDialog(next) {
    setNotice('')
    setActionError('')
    setDialog(next)
  }

  async function handleActionResult(promise, successMessage) {
    try {
      const result = await promise
      setDialog(null)

      if (result?.temporaryPassword) {
        setIssuedPassword({
          user: result.user,
          temporaryPassword: result.temporaryPassword,
        })
      } else {
        setNotice(successMessage)
      }

      await Promise.all([loadUsers(), loadEmployees()])
    } catch (error) {
      if (error.errorCode === 'concurrency_conflict' || error.errorCode === 'invalid_state') {
        setDialog(null)
        await loadUsers()
        setActionError(getUserErrorMessage(error))
        return
      }

      throw error
    }
  }

  return (
    <section className={styles.page}>
      <div className={styles.pageHeader}>
        <div>
          <h1>Usuarios</h1>
          <p>
            Cuentas de acceso al sistema. Solo los administradores crean
            usuarios; cada cuenta nueva recibe una contraseña temporal que
            debe cambiarse en el primer ingreso.
          </p>
        </div>
        <Button onClick={() => openDialog({ type: 'create' })}>
          <UserPlus size={18} aria-hidden="true" />
          Nuevo usuario
        </Button>
      </div>

      <div className={usersStyles.toolbar}>
        <input
          className={usersStyles.searchInput}
          type="search"
          placeholder="Buscar por correo o empleado"
          aria-label="Buscar usuarios"
          value={searchTerm}
          onChange={(event) => setSearchTerm(event.target.value)}
        />
        <select
          className={styles.select}
          aria-label="Filtrar por rol"
          value={roleFilter}
          onChange={(event) => setRoleFilter(event.target.value)}
        >
          <option value="">Todos los roles</option>
          {allRoleCodes.map((roleCode) => (
            <option key={roleCode} value={roleCode}>{getRoleLabel(roleCode)}</option>
          ))}
        </select>
        <select
          className={styles.select}
          aria-label="Filtrar por estado"
          value={statusFilter}
          onChange={(event) => setStatusFilter(event.target.value)}
        >
          <option value="">Todos los estados</option>
          <option value="active">Activos</option>
          <option value="inactive">Inactivos</option>
        </select>
      </div>

      {notice ? <Alert variant="success">{notice}</Alert> : null}
      {actionError ? <Alert variant="error">{actionError}</Alert> : null}
      {loadError ? <Alert variant="error">{loadError}</Alert> : null}

      <div className={styles.tableShell}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th>Usuario</th>
              <th>Rol</th>
              <th>Estado</th>
              <th>Último ingreso</th>
              <th aria-label="Acciones" />
            </tr>
          </thead>
          <tbody>
            {isLoading ? (
              <tr>
                <td colSpan="5" className={usersStyles.loadingCell}>Cargando usuarios</td>
              </tr>
            ) : null}

            {!isLoading && users.length === 0 ? (
              <tr>
                <td colSpan="5" className={usersStyles.emptyCell}>
                  No hay usuarios con esos filtros
                </td>
              </tr>
            ) : null}

            {!isLoading
              ? users.map((user) => (
                <tr key={user.userId}>
                  <td>
                    <div className={usersStyles.userCell}>
                      <strong>{user.emailAddress}</strong>
                      <span>{user.employeeName ?? 'Sin empleado vinculado'}</span>
                    </div>
                  </td>
                  <td>{getRoleLabel(user.roleCode)}</td>
                  <td>
                    <div className={usersStyles.badges}>
                      <Badge variant={user.isActive ? 'success' : 'neutral'}>
                        {user.isActive ? 'Activa' : 'Inactiva'}
                      </Badge>
                      {user.isActive && user.requiresPasswordChange ? (
                        <Badge variant="warning">Contraseña temporal</Badge>
                      ) : null}
                      {user.isLockedOut ? <Badge variant="danger">Bloqueada</Badge> : null}
                    </div>
                  </td>
                  <td className={usersStyles.muted}>
                    {formatDateTime(user.lastLoginAtUtc) ?? 'Nunca'}
                  </td>
                  <td>
                    <div className={usersStyles.actions}>
                      {user.userId === currentUserId ? (
                        <Badge variant="info">Tu cuenta</Badge>
                      ) : null}
                      {canManage(user) ? (
                        <>
                          <Button
                            variant="secondary"
                            size="small"
                            aria-label={`Cambiar rol de ${user.emailAddress}`}
                            onClick={() => openDialog({ type: 'role', user })}
                          >
                            <ShieldCheck size={16} aria-hidden="true" />
                            Rol
                          </Button>
                          {user.isActive ? (
                            <Button
                              variant="secondary"
                              size="small"
                              aria-label={`Restablecer contraseña de ${user.emailAddress}`}
                              onClick={() => openDialog({ type: 'reset', user })}
                            >
                              <KeyRound size={16} aria-hidden="true" />
                              Contraseña
                            </Button>
                          ) : null}
                          <Button
                            variant={user.isActive ? 'danger' : 'secondary'}
                            size="small"
                            aria-label={`${user.isActive ? 'Desactivar' : 'Reactivar'} ${user.emailAddress}`}
                            onClick={() => openDialog({ type: 'status', user })}
                          >
                            {user.isActive
                              ? <UserX size={16} aria-hidden="true" />
                              : <UserCheck size={16} aria-hidden="true" />}
                            {user.isActive ? 'Desactivar' : 'Reactivar'}
                          </Button>
                        </>
                      ) : null}
                    </div>
                  </td>
                </tr>
              ))
              : null}
          </tbody>
        </table>
      </div>

      {dialog?.type === 'create' ? (
        <CreateUserModal
          assignableRoles={assignableRoles}
          employees={employeesWithoutUser}
          onClose={() => setDialog(null)}
          onSubmit={(values) => handleActionResult(
            createUser({ accessToken, ...values }),
          )}
        />
      ) : null}

      {dialog?.type === 'role' ? (
        <ChangeRoleModal
          user={dialog.user}
          assignableRoles={assignableRoles}
          onClose={() => setDialog(null)}
          onSubmit={(roleCode) => handleActionResult(
            changeUserRole({
              accessToken,
              userId: dialog.user.userId,
              roleCode,
              expectedRowVersion: dialog.user.rowVersion,
            }),
            `${dialog.user.emailAddress} ahora es ${getRoleLabel(roleCode).toLowerCase()}. Sus sesiones se cerraron para aplicar el cambio.`,
          )}
        />
      ) : null}

      {dialog?.type === 'status' ? (
        <ConfirmModal
          title={dialog.user.isActive ? 'Desactivar usuario' : 'Reactivar usuario'}
          subtitle={dialog.user.emailAddress}
          confirmText={dialog.user.isActive ? 'Desactivar' : 'Reactivar'}
          confirmVariant={dialog.user.isActive ? 'danger' : 'primary'}
          message={dialog.user.isActive
            ? 'No podrá iniciar sesión y sus sesiones abiertas se cerrarán de inmediato. Sus datos y su historial se conservan.'
            : 'Podrá volver a iniciar sesión con su contraseña actual. Si la olvidó, restablécela después.'}
          onClose={() => setDialog(null)}
          onConfirm={() => handleActionResult(
            setUserStatus({
              accessToken,
              userId: dialog.user.userId,
              isActive: !dialog.user.isActive,
              expectedRowVersion: dialog.user.rowVersion,
            }),
            `${dialog.user.emailAddress} fue ${dialog.user.isActive ? 'desactivado' : 'reactivado'}.`,
          )}
        />
      ) : null}

      {dialog?.type === 'reset' ? (
        <ConfirmModal
          title="Restablecer contraseña"
          subtitle={dialog.user.emailAddress}
          confirmText="Generar contraseña temporal"
          message="Se genera una contraseña temporal nueva, su contraseña actual deja de funcionar y sus sesiones se cierran. También se desbloquea la cuenta si estaba bloqueada."
          onClose={() => setDialog(null)}
          onConfirm={() => handleActionResult(
            resetUserPassword({
              accessToken,
              userId: dialog.user.userId,
              expectedRowVersion: dialog.user.rowVersion,
            }),
          )}
        />
      ) : null}

      {issuedPassword ? (
        <TemporaryPasswordModal
          user={issuedPassword.user}
          temporaryPassword={issuedPassword.temporaryPassword}
          onClose={() => setIssuedPassword(null)}
        />
      ) : null}
    </section>
  )
}

function CreateUserModal({
  assignableRoles,
  employees,
  onClose,
  onSubmit,
}) {
  const [values, setValues] = useState({
    emailAddress: '',
    roleCode: assignableRoles.includes('Employee') ? 'Employee' : assignableRoles[0] ?? '',
    employeeId: '',
  })
  const [error, setError] = useState('')
  const [isSaving, setIsSaving] = useState(false)

  function handleChange(event) {
    const { name, value } = event.target

    setValues((current) => ({ ...current, [name]: value }))
    setError('')
  }

  async function handleSubmit(event) {
    event.preventDefault()

    if (!/^\S+@\S+\.\S+$/.test(values.emailAddress.trim())) {
      setError('Ingresa un correo válido.')
      return
    }

    setIsSaving(true)

    try {
      await onSubmit({
        emailAddress: values.emailAddress.trim(),
        roleCode: values.roleCode,
        employeeId: values.employeeId ? Number(values.employeeId) : null,
      })
    } catch (requestError) {
      setError(getUserErrorMessage(requestError))
      setIsSaving(false)
    }
  }

  return (
    <Modal
      title="Nuevo usuario"
      subtitle="Se genera una contraseña temporal que verás una sola vez."
      isBusy={isSaving}
      onClose={onClose}
    >
      {/* noValidate: our own validation shows the messages in Spanish. */}
      <form className={usersStyles.form} onSubmit={handleSubmit} noValidate>
        {error ? <Alert variant="error">{error}</Alert> : null}

        <FormField id="user-email" label="Correo">
          <input
            id="user-email"
            name="emailAddress"
            type="email"
            autoComplete="off"
            maxLength={254}
            className={usersStyles.input}
            value={values.emailAddress}
            onChange={handleChange}
          />
        </FormField>

        <FormField
          id="user-role"
          label="Rol"
          hint={assignableRoles.length < allRoleCodes.length
            ? 'Solo un superadministrador puede crear administradores.'
            : undefined}
        >
          <select
            id="user-role"
            name="roleCode"
            className={usersStyles.input}
            value={values.roleCode}
            onChange={handleChange}
          >
            {assignableRoles.map((roleCode) => (
              <option key={roleCode} value={roleCode}>{getRoleLabel(roleCode)}</option>
            ))}
          </select>
        </FormField>

        <FormField
          id="user-employee"
          label="Empleado vinculado (opcional)"
          hint="Vincularlo le permite ver sus vacaciones y boletas."
        >
          <select
            id="user-employee"
            name="employeeId"
            className={usersStyles.input}
            value={values.employeeId}
            onChange={handleChange}
          >
            <option value="">Sin empleado</option>
            {employees.map((employee) => (
              <option key={employee.employeeId} value={employee.employeeId}>
                {employee.firstName} {employee.lastName}
              </option>
            ))}
          </select>
        </FormField>

        <FormActions isSaving={isSaving} submitText="Crear usuario" onCancel={onClose} />
      </form>
    </Modal>
  )
}

function ChangeRoleModal({
  user,
  assignableRoles,
  onClose,
  onSubmit,
}) {
  const [roleCode, setRoleCode] = useState(user.roleCode)
  const [error, setError] = useState('')
  const [isSaving, setIsSaving] = useState(false)

  async function handleSubmit(event) {
    event.preventDefault()

    if (roleCode === user.roleCode) {
      setError('Selecciona un rol diferente al actual.')
      return
    }

    setIsSaving(true)

    try {
      await onSubmit(roleCode)
    } catch (requestError) {
      setError(getUserErrorMessage(requestError))
      setIsSaving(false)
    }
  }

  return (
    <Modal
      title="Cambiar rol"
      subtitle={user.emailAddress}
      isBusy={isSaving}
      onClose={onClose}
    >
      <form className={usersStyles.form} onSubmit={handleSubmit}>
        {error ? <Alert variant="error">{error}</Alert> : null}

        <FormField
          id="user-new-role"
          label="Rol"
          hint="Sus sesiones se cierran para que el nuevo rol se aplique de inmediato."
        >
          <select
            id="user-new-role"
            className={usersStyles.input}
            value={roleCode}
            onChange={(event) => {
              setRoleCode(event.target.value)
              setError('')
            }}
          >
            {assignableRoles.map((code) => (
              <option key={code} value={code}>{getRoleLabel(code)}</option>
            ))}
          </select>
        </FormField>

        <FormActions isSaving={isSaving} submitText="Guardar rol" onCancel={onClose} />
      </form>
    </Modal>
  )
}

function ConfirmModal({
  title,
  subtitle,
  message,
  confirmText,
  confirmVariant = 'primary',
  onClose,
  onConfirm,
}) {
  const [error, setError] = useState('')
  const [isSaving, setIsSaving] = useState(false)

  async function handleSubmit(event) {
    event.preventDefault()
    setIsSaving(true)

    try {
      await onConfirm()
    } catch (requestError) {
      setError(getUserErrorMessage(requestError))
      setIsSaving(false)
    }
  }

  return (
    <Modal title={title} subtitle={subtitle} isBusy={isSaving} onClose={onClose}>
      <form className={usersStyles.form} onSubmit={handleSubmit}>
        {error ? <Alert variant="error">{error}</Alert> : null}
        <p className={usersStyles.muted}>{message}</p>
        <FormActions
          isSaving={isSaving}
          submitText={confirmText}
          submitVariant={confirmVariant}
          savingText="Procesando..."
          onCancel={onClose}
        />
      </form>
    </Modal>
  )
}

function TemporaryPasswordModal({ user, temporaryPassword, onClose }) {
  const [copied, setCopied] = useState(false)

  async function copyPassword() {
    try {
      await navigator.clipboard.writeText(temporaryPassword)
      setCopied(true)
    } catch {
      setCopied(false)
    }
  }

  return (
    <Modal
      title="Contraseña temporal"
      subtitle={user.emailAddress}
      onClose={onClose}
    >
      <Alert variant="warning">
        Cópiala ahora: no se vuelve a mostrar y el sistema solo guarda una
        versión cifrada.
      </Alert>

      <div className={usersStyles.passwordBox}>
        <code aria-label="Contraseña temporal">{temporaryPassword}</code>
        <Button variant="secondary" size="small" onClick={copyPassword}>
          <Copy size={16} aria-hidden="true" />
          {copied ? 'Copiada' : 'Copiar'}
        </Button>
      </div>

      <ol className={usersStyles.steps}>
        <li>Entrégala a la persona por un medio seguro.</li>
        <li>
          Vence el {formatDateTime(user.temporaryPasswordExpiresAtUtc)}.
        </li>
        <li>Al iniciar sesión, el sistema le pedirá crear su propia contraseña.</li>
      </ol>

      <div className={usersStyles.actions}>
        <Button onClick={onClose}>Listo</Button>
      </div>
    </Modal>
  )
}
