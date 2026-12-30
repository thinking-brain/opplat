export interface AdminTenant {
  id: string;
  identifier: string;
  name: string;
  databaseName: string;
  databaseSchema: string;
  userCount: number;
  isActive: boolean;
}

export interface UpsertTenantRequest {
  id?: string;
  identifier: string;
  name: string;
  databaseName: string;
  databaseSchema: string;
  isActive: boolean;
}

export interface TenantProvisioningResult {
  tenantId: string;
  tenantIdentifier: string;
  databaseSchema: string;
  databaseName: string;
  databaseInstanceIdentifier: string;
  succeeded: boolean;
  alreadyProvisioned: boolean;
  errorMessage?: string;
  executedAt: string;
}

export interface PlatformFiscalSettings {
  companyName?: string | null;
  taxId?: string | null;
  address?: string | null;
  country?: string | null;
  email?: string | null;
  phone?: string | null;
  website?: string | null;
  vatRate: number;
  isSaved: boolean;
}
