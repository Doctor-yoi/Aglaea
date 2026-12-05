import type { ClientApprovalState, ClientDto } from '@/api/components'

export function clientName(client: Pick<ClientDto, 'displayName' | 'computerName' | 'cuid'>) {
  return client.displayName || client.computerName || client.cuid
}

export const approvalLabels: Record<ClientApprovalState, string> = {
  Pending: '待审批',
  Approved: '已批准',
  Rejected: '已拒绝',
}

export const approvalTagTypes: Record<ClientApprovalState, 'warning' | 'success' | 'error'> = {
  Pending: 'warning',
  Approved: 'success',
  Rejected: 'error',
}
