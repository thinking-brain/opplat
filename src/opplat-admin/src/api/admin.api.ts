import { adminAxiosClient } from './axiosClient';
import type {
  AdminTenant,
  PlatformFiscalSettings,
  TenantProvisioningResult,
  UpsertTenantRequest,
} from '../types';

export const adminApi = {
  getFiscalSettings: async (): Promise<PlatformFiscalSettings> => {
    const response = await adminAxiosClient.get<PlatformFiscalSettings>('/admin/fiscal-settings');
    return response.data;
  },

  saveFiscalSettings: async (settings: PlatformFiscalSettings): Promise<PlatformFiscalSettings> => {
    const response = await adminAxiosClient.put<PlatformFiscalSettings>('/admin/fiscal-settings', settings);
    return response.data;
  },

  listTenants: async (): Promise<AdminTenant[]> => {
    const response = await adminAxiosClient.get<AdminTenant[]>('/admin/tenants');
    return response.data;
  },

  createTenant: async (request: UpsertTenantRequest): Promise<AdminTenant> => {
    const response = await adminAxiosClient.post<AdminTenant>('/admin/tenants', request);
    return response.data;
  },

  updateTenant: async (identifier: string, request: UpsertTenantRequest): Promise<AdminTenant> => {
    const response = await adminAxiosClient.put<AdminTenant>(`/admin/tenants/${identifier}`, request);
    return response.data;
  },

  deactivateTenant: async (identifier: string): Promise<void> => {
    await adminAxiosClient.delete(`/admin/tenants/${identifier}`);
  },

  provisionTenant: async (identifier: string): Promise<TenantProvisioningResult> => {
    const response = await adminAxiosClient.post<TenantProvisioningResult>(
      `/admin/core/tenants/${identifier}/provision`,
    );
    return response.data;
  },
};
