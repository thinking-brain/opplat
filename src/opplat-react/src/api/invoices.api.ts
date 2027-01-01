import { salesAxiosClient } from './axiosClient';
import { Invoice, TenantFiscalSettings, ResponseDto, OnboardingStatus, OnboardingStepData, OnboardingStepKey, VerifactuStatus } from '../types';

export const invoicesApi = {
  list: async (): Promise<Invoice[]> => {
    const response = await salesAxiosClient.get<Invoice[]>('/invoices');
    return response.data;
  },

  get: async (id: string): Promise<Invoice> => {
    const response = await salesAxiosClient.get<Invoice>(`/invoices/${id}`);
    return response.data;
  },

  create: async (invoice: Omit<Invoice, 'id' | 'number' | 'fullNumber' | 'fiscalRecord'>): Promise<ResponseDto> => {
    const response = await salesAxiosClient.post<ResponseDto>('/invoices', invoice);
    return response.data;
  },

  issue: async (id: string): Promise<ResponseDto> => {
    const response = await salesAxiosClient.post<ResponseDto>(`/invoices/${id}/issue`);
    return response.data;
  },

  cancel: async (id: string): Promise<ResponseDto> => {
    const response = await salesAxiosClient.post<ResponseDto>(`/invoices/${id}/cancel`);
    return response.data;
  },

  getSettings: async (): Promise<TenantFiscalSettings> => {
    const response = await salesAxiosClient.get<TenantFiscalSettings>('/invoicing/settings');
    return response.data;
  },

  saveSettings: async (settings: TenantFiscalSettings): Promise<ResponseDto> => {
    const response = await salesAxiosClient.put<ResponseDto>('/invoicing/settings', settings);
    return response.data;
  },

  getLogo: async (): Promise<Blob | null> => {
    const response = await salesAxiosClient.get<Blob>('/invoicing/settings/logo', {
      responseType: 'blob',
      validateStatus: status => status === 200 || status === 404,
    });
    return response.status === 200 ? response.data : null;
  },

  uploadLogo: async (file: File): Promise<ResponseDto> => {
    const data = new FormData();
    data.append('file', file);
    const response = await salesAxiosClient.put<ResponseDto>('/invoicing/settings/logo', data);
    return response.data;
  },

  deleteLogo: async (): Promise<ResponseDto> => {
    const response = await salesAxiosClient.delete<ResponseDto>('/invoicing/settings/logo');
    return response.data;
  },

  getVerifactuStatus: async (): Promise<VerifactuStatus> => {
    const response = await salesAxiosClient.get<VerifactuStatus>('/invoicing/settings/verifactu');
    return response.data;
  },

  uploadCertificate: async (file: File, password: string): Promise<ResponseDto> => {
    const data = new FormData();
    data.append('file', file);
    data.append('password', password);
    const response = await salesAxiosClient.put<ResponseDto>('/invoicing/settings/verifactu/certificate', data);
    return response.data;
  },

  deleteCertificate: async (): Promise<ResponseDto> => {
    const response = await salesAxiosClient.delete<ResponseDto>('/invoicing/settings/verifactu/certificate');
    return response.data;
  },

  resubmit: async (id: string): Promise<ResponseDto> => {
    const response = await salesAxiosClient.post<ResponseDto>(`/invoices/${id}/resubmit`);
    return response.data;
  },

  getOnboarding: async (): Promise<OnboardingStatus> => {
    const response = await salesAxiosClient.get<OnboardingStatus>('/onboarding');
    return response.data;
  },

  completeOnboardingStep: async (step: OnboardingStepKey, data: OnboardingStepData): Promise<OnboardingStatus> => {
    const response = await salesAxiosClient.post<OnboardingStatus>(`/onboarding/steps/${step}`, data);
    return response.data;
  },
};
