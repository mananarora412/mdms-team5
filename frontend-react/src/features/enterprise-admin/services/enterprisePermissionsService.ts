import { apiClient } from "../../../services/http";

export interface PermissionDefinition {
  permissionKey: string;
  displayName: string;
  description: string;
  category: string;
  supportedRoles: string[];
}

export interface PermissionMatrixItem {
  roleName: string;
  permissionKey: string;
  displayName: string;
  description: string;
  category: string;
  isGranted: boolean;
  defaultGranted: boolean;
  isEditable: boolean;
  protectionReason: string | null;
  updatedByUserId: number | null;
  updatedAtUtc: string | null;
}

export interface RolePermissionMatrix {
  roles: string[];
  catalog: PermissionDefinition[];
  permissions: PermissionMatrixItem[];
}

export async function getRolePermissionMatrix() {
  const { data } = await apiClient.get<RolePermissionMatrix>("/api/enterprisesettings/permissions");
  return data;
}

export async function updateRolePermissionMatrix(permissions: Array<{ roleName: string; permissionKey: string; isGranted: boolean }>) {
  const { data } = await apiClient.put<RolePermissionMatrix>("/api/enterprisesettings/permissions", { permissions });
  return data;
}
