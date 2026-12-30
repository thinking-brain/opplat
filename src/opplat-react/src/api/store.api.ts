import { authAxiosClient, salesAxiosClient } from './axiosClient';
import type {
  OnlineStoreOverview,
  StoreCatalogItem,
  StoreDomain,
  StoreDomainOffer,
  StoreImage,
  StoreOrder,
  StoreSettings,
} from '../types/store';

const addOns = '/billing/add-ons/online-store';

export const storeApi = {
  // Add-on billing: plan, traffic tier and domain charges
  overview: async (): Promise<OnlineStoreOverview> => (await authAxiosClient.get<OnlineStoreOverview>(`${addOns}/`)).data,

  enable: async (trafficPlanCode: string, subdomain: string): Promise<OnlineStoreOverview> =>
    (await authAxiosClient.post<OnlineStoreOverview>(`${addOns}/`, { trafficPlanCode, subdomain })).data,

  changePlan: async (trafficPlanCode: string): Promise<OnlineStoreOverview> =>
    (await authAxiosClient.put<OnlineStoreOverview>(`${addOns}/traffic-plan`, { trafficPlanCode })).data,

  cancel: async (): Promise<OnlineStoreOverview> => (await authAxiosClient.post<OnlineStoreOverview>(`${addOns}/cancel`)).data,

  reactivate: async (): Promise<OnlineStoreOverview> =>
    (await authAxiosClient.post<OnlineStoreOverview>(`${addOns}/reactivate`)).data,

  searchDomains: async (name: string): Promise<StoreDomainOffer[]> =>
    (await authAxiosClient.get<StoreDomainOffer[]>(`${addOns}/domains/search`, { params: { name } })).data,

  purchaseDomain: async (domain: string, registrantEmail: string): Promise<StoreDomain> =>
    (await authAxiosClient.post<StoreDomain>(`${addOns}/domains/purchase`, { domain, registrantEmail })).data,

  addOwnedDomain: async (host: string): Promise<StoreDomain> =>
    (await authAxiosClient.post<StoreDomain>(`${addOns}/domains`, { host })).data,

  verifyDomain: async (domainId: string): Promise<StoreDomain> =>
    (await authAxiosClient.post<StoreDomain>(`${addOns}/domains/${domainId}/verify`)).data,

  // Store administration
  getSettings: async (): Promise<StoreSettings> => (await salesAxiosClient.get<StoreSettings>('/store/settings')).data,

  saveSettings: async (settings: StoreSettings): Promise<StoreSettings> =>
    (await salesAxiosClient.put<StoreSettings>('/store/settings', settings)).data,

  catalog: async (): Promise<StoreCatalogItem[]> => (await salesAxiosClient.get<StoreCatalogItem[]>('/store/catalog')).data,

  saveProduct: async (
    productForSaleId: string,
    product: { published: boolean; title?: string | null; publicDescription?: string | null; sortOrder: number; maxPerOrder?: number | null },
  ): Promise<StoreCatalogItem> =>
    (await salesAxiosClient.put<StoreCatalogItem>(`/store/products/${productForSaleId}`, product)).data,

  uploadImage: async (productForSaleId: string, file: File, altText?: string): Promise<StoreImage> => {
    const form = new FormData();
    form.append('file', file);
    if (altText) form.append('altText', altText);
    return (await salesAxiosClient.post<StoreImage>(`/store/products/${productForSaleId}/images`, form)).data;
  },

  deleteImage: async (imageId: string): Promise<void> => {
    await salesAxiosClient.delete(`/store/images/${imageId}`);
  },

  orders: async (status?: string): Promise<StoreOrder[]> =>
    (await salesAxiosClient.get<StoreOrder[]>('/store/orders', { params: { status } })).data,

  confirmPayment: async (id: string): Promise<StoreOrder> =>
    (await salesAxiosClient.post<StoreOrder>(`/store/orders/${id}/confirm-payment`)).data,

  fulfill: async (id: string): Promise<StoreOrder> => (await salesAxiosClient.post<StoreOrder>(`/store/orders/${id}/fulfill`)).data,

  cancelOrder: async (id: string): Promise<StoreOrder> => (await salesAxiosClient.post<StoreOrder>(`/store/orders/${id}/cancel`)).data,
};

/** `error` from a failed store call, falling back to a generic message. */
export const storeErrorMessage = (error: unknown, fallback: string): string => {
  const message = (error as { response?: { data?: { error?: string } } })?.response?.data?.error;
  return message ?? fallback;
};
