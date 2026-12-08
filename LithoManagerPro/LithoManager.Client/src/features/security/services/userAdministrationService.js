import { apiRequest } from '../../../services/apiClient.js'

const basePath = '/api/security/users'

export function getUsers({
  accessToken,
  searchTerm,
  roleCode,
  isActive,
  signal,
}) {
  const query = new URLSearchParams()

  if (searchTerm?.trim()) {
    query.set('searchTerm', searchTerm.trim())
  }

  if (roleCode) {
    query.set('roleCode', roleCode)
  }

  if (isActive !== null && isActive !== undefined) {
    query.set('isActive', String(isActive))
  }

  const path = query.size > 0 ? `${basePath}?${query.toString()}` : basePath

  return apiRequest(path, { accessToken, signal })
}

export function getAssignableRoles({ accessToken, signal }) {
  return apiRequest(`${basePath}/assignable-roles`, { accessToken, signal })
}

/** Returns { user, temporaryPassword }. */
export function createUser({
  accessToken,
  emailAddress,
  roleCode,
  employeeId,
}) {
  return apiRequest(basePath, {
    method: 'POST',
    accessToken,
    body: {
      emailAddress,
      roleCode,
      employeeId: employeeId || null,
    },
  })
}

export function changeUserRole({
  accessToken,
  userId,
  roleCode,
  expectedRowVersion,
}) {
  return apiRequest(`${basePath}/${userId}/role`, {
    method: 'PATCH',
    accessToken,
    body: { roleCode, expectedRowVersion },
  })
}

export function setUserStatus({
  accessToken,
  userId,
  isActive,
  expectedRowVersion,
}) {
  return apiRequest(`${basePath}/${userId}/status`, {
    method: 'PATCH',
    accessToken,
    body: { isActive, expectedRowVersion },
  })
}

/** Returns { user, temporaryPassword }. */
export function resetUserPassword({
  accessToken,
  userId,
  expectedRowVersion,
}) {
  return apiRequest(`${basePath}/${userId}/temporary-password`, {
    method: 'POST',
    accessToken,
    body: { expectedRowVersion },
  })
}
