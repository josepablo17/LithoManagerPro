// Roles that can open user administration (UserAdministration policy).
export const userAdministrationRoles = new Set([
  'SuperAdministrator',
  'HumanResourcesAdministrator',
])

const roleLabels = {
  SuperAdministrator: 'Superadministrador',
  HumanResourcesAdministrator: 'Administrador de RRHH',
  HumanResourcesStaff: 'Personal de RRHH',
  Employee: 'Empleado',
}

export const allRoleCodes = Object.keys(roleLabels)

export function getRoleLabel(roleCode) {
  return roleLabels[roleCode] ?? roleCode
}

export function getUserErrorMessage(error) {
  const messages = {
    duplicate_email: 'Ya existe un usuario con ese correo.',
    role_not_allowed:
      'Solo un superadministrador puede administrar cuentas de administradores.',
    self_modification:
      'No puedes cambiar el rol, el estado ni la contraseña de tu propia cuenta desde aquí.',
    employee_already_linked: 'Ese empleado ya tiene un usuario.',
    employee_inactive: 'El empleado no está activo.',
    invalid_state:
      'La cuenta ya está en ese estado o debe reactivarse antes de restablecer la contraseña.',
    concurrency_conflict:
      'La cuenta fue modificada en otra sesión. Actualizamos la lista; inténtalo de nuevo.',
    invalid_request: 'Revisa los datos: el correo debe ser válido.',
  }

  return messages[error?.errorCode]
    ?? error?.message
    ?? 'No pudimos completar la operación. Inténtalo de nuevo.'
}

export function formatDateTime(value) {
  if (!value) {
    return null
  }

  return new Intl.DateTimeFormat('es-CR', {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(new Date(value))
}
