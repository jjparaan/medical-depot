import type { PermissionKey, Role } from '@/features/auth'

export type InquiryStatus = 'New' | 'Contacted' | 'Closed'
export interface UserSummary {
  id: string
  username: string
  fullName: string
  roles: Role[]
}
export interface CreateUserInput {
  username: string
  fullName: string
  password: string
  role: 'Staff' | 'Investor'
}
export interface PermissionInfo {
  key: PermissionKey
  label: string
  description: string
  /** System Config and Roles: only the SuperAdmin role can hold them, so no other role's box can be ticked. */
  superAdminOnly: boolean
}
export interface RoleAccess {
  name: Role
  /** SuperAdmin: always has every permission and cannot be edited. */
  locked: boolean
  permissions: PermissionKey[]
  userCount: number
}
export interface RolesMatrix {
  permissions: PermissionInfo[]
  roles: RoleAccess[]
}
/** One changed role in the bulk save. */
export interface RoleUpdate {
  name: Role
  permissions: PermissionKey[]
}
export interface SystemSetting {
  id: string
  name: string
  value: string
  remarks: string | null
  modifiedOn: string
}
export interface CreateSettingInput {
  name: string
  value: string
  remarks: string | null
}
/** One changed row in the bulk save; the name is fixed so it is never sent. */
export interface SettingUpdate {
  id: string
  value: string
  remarks: string | null
}
export interface InquiryLine {
  productId: string
  productName: string
  quantity: number
  isPrescriptionOnly: boolean
}
export interface Inquiry {
  id: string
  customerName: string
  phone: string
  email: string | null
  message: string | null
  status: InquiryStatus
  createdAt: string
  items: InquiryLine[]
}
export interface LowStockItem {
  productId: string
  sku: string
  name: string
  stockOnHand: number
  reorderLevel: number
}
export interface DashboardSummary {
  totalProducts: number
  publishedProducts: number
  unitsOnHand: number
  inventoryCostValue: number
  inventoryRetailValue: number
  lowStockCount: number
  outOfStockCount: number
  openInquiries: number
  lowStock: LowStockItem[]
}
