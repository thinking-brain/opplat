// Same-origin calls: the dev server (or the production reverse proxy) forwards /public to the API.
const BASE = '/public/store';

export interface PublicStore {
  storeName: string;
  description?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
  currency: string;
  isOpen: boolean;
  showPoweredByBadge: boolean;
  pickupInstructions?: string | null;
  bankTransferInstructions?: string | null;
  cardPaymentsEnabled: boolean;
}

export interface PublicProduct {
  id: string;
  name: string;
  description?: string | null;
  price: number;
  currency: string;
  inStock: boolean;
  maxQuantity: number;
  images: { url: string; altText?: string | null }[];
}

export type OnlinePaymentMethod = 'PayOnPickup' | 'BankTransfer' | 'Card';

export interface CheckoutRequest {
  customerName: string;
  customerEmail: string;
  customerPhone?: string;
  notes?: string;
  paymentMethod: OnlinePaymentMethod;
  lines: { productId: string; quantity: number }[];
  shippingAddressId?: string;
  billingAddressId?: string;
  requestInvoice?: boolean;
}

export interface OrderConfirmation {
  number: number;
  token: string;
  status: string;
  total: number;
  currency: string;
  reservedUntil?: string | null;
  paymentInstructions?: string | null;
  paymentMethod: OnlinePaymentMethod | '';
  paymentDeclined: boolean;
}

export interface CardPaymentStart {
  kind: 'redirect' | 'test';
  actionUrl: string;
  fields: Record<string, string>;
}

export interface SocialProvider {
  provider: string;
  clientId: string;
}

export interface Address {
  id: string;
  kind: 'Shipping' | 'Billing';
  label?: string | null;
  recipientName: string;
  company?: string | null;
  line1: string;
  line2?: string | null;
  postalCode: string;
  city: string;
  region?: string | null;
  countryCode: string;
  phone?: string | null;
  isDefault: boolean;
}

export type AddressInput = Omit<Address, 'id'>;

export interface TaxProfile {
  legalName: string;
  taxId: string;
  countryCode: string;
  isBusiness: boolean;
}

export interface SavedCard {
  id: string;
  provider: string;
  brand?: string | null;
  last4: string;
  expMonth: number;
  expYear: number;
  holderName?: string | null;
  isDefault: boolean;
  expired: boolean;
}

export interface Customer {
  id: string;
  email: string;
  displayName: string;
  phone?: string | null;
  pictureUrl?: string | null;
  taxProfile?: TaxProfile | null;
  addresses: Address[];
  paymentMethods: SavedCard[];
}

export interface ShopSession {
  accessToken: string;
  expiresAt: string;
  customer: Customer;
}

export interface MyOrder {
  id: string;
  number: number;
  status: string;
  paymentMethod: string;
  totalAmount: number;
  currency: string;
  createdAt: string;
  shippingAddress?: string | null;
  lines: { productName: string; quantity: number; unitPrice: number }[];
}

export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message);
  }
}

type CallInit = RequestInit & { token?: string | null };

async function call<T>(path: string, tenant?: string, init?: CallInit): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (tenant) headers['X-Tenant-Identifier'] = tenant;
  if (init?.body) headers['Content-Type'] = 'application/json';
  if (init?.token) headers.Authorization = `Bearer ${init.token}`;

  const response = await fetch(`${BASE}${path}`, { ...init, headers });
  if (!response.ok) {
    const body = await response.json().catch(() => null) as { error?: string } | null;
    throw new ApiError(body?.error ?? `Error ${response.status}`, response.status);
  }

  return response.status === 204 ? (undefined as T) : (response.json() as Promise<T>);
}

const json = (method: string, body?: unknown, token?: string | null): CallInit =>
  ({ method, body: body === undefined ? undefined : JSON.stringify(body), token });

export const storefrontApi = {
  resolveHost: (host: string) => call<{ tenantIdentifier: string }>(`/resolve?host=${encodeURIComponent(host)}`),
  store: (tenant: string) => call<PublicStore>('/', tenant),
  products: (tenant: string) => call<PublicProduct[]>('/products', tenant),
  product: (tenant: string, id: string) => call<PublicProduct>(`/products/${id}`, tenant),
  placeOrder: (tenant: string, request: CheckoutRequest, token?: string | null) =>
    call<OrderConfirmation>('/orders', tenant, json('POST', request, token)),
  order: (tenant: string, token: string) => call<OrderConfirmation>(`/orders/${encodeURIComponent(token)}`, tenant),
  payOrder: (
    tenant: string,
    orderToken: string,
    body: { returnBaseUrl: string; savedPaymentMethodId?: string; saveCard?: boolean },
    token?: string | null,
  ) => call<CardPaymentStart>(`/orders/${encodeURIComponent(orderToken)}/pay`, tenant, json('POST', body, token)),
  simulatePayment: (tenant: string, orderToken: string, approve: boolean) =>
    call<OrderConfirmation>(`/orders/${encodeURIComponent(orderToken)}/simulate-payment`, tenant, json('POST', { approve })),

  providers: (tenant: string) => call<SocialProvider[]>('/auth/providers', tenant),
  signIn: (tenant: string, provider: string, idToken: string, nonce?: string) =>
    call<ShopSession>('/auth/social', tenant, json('POST', { provider, idToken, nonce })),

  me: (tenant: string, token: string) => call<Customer>('/me/', tenant, { token }),
  updateProfile: (tenant: string, token: string, body: { displayName: string; phone?: string }) =>
    call<Customer>('/me/', tenant, json('PUT', body, token)),
  deleteAccount: (tenant: string, token: string) => call<void>('/me/', tenant, json('DELETE', undefined, token)),
  saveTax: (tenant: string, token: string, body: TaxProfile) => call<Customer>('/me/tax-profile', tenant, json('PUT', body, token)),
  deleteTax: (tenant: string, token: string) => call<Customer>('/me/tax-profile', tenant, json('DELETE', undefined, token)),
  saveAddress: (tenant: string, token: string, body: AddressInput, id?: string) =>
    call<Address>(id ? `/me/addresses/${id}` : '/me/addresses', tenant, json(id ? 'PUT' : 'POST', body, token)),
  deleteAddress: (tenant: string, token: string, id: string) => call<void>(`/me/addresses/${id}`, tenant, json('DELETE', undefined, token)),
  setDefaultCard: (tenant: string, token: string, id: string) =>
    call<SavedCard>(`/me/payment-methods/${id}/default`, tenant, json('PUT', undefined, token)),
  deleteCard: (tenant: string, token: string, id: string) => call<void>(`/me/payment-methods/${id}`, tenant, json('DELETE', undefined, token)),
  myOrders: (tenant: string, token: string) => call<MyOrder[]>('/me/orders', tenant, { token }),
};
