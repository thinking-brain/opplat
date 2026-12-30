export interface StoreTrafficPlan {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  monthlyPrice: number;
  currency: string;
  maxMonthlyPageViews: number;
  maxMonthlyOrders: number;
  maxImageStorageGb: number;
  hardCap: boolean;
  overageBlockViews: number;
  overageBlockPrice: number;
  showPoweredByBadge: boolean;
}

export interface StoreDomain {
  id: string;
  host: string;
  mode: 'OpplatSubdomain' | 'CustomOwned' | 'CustomPurchased';
  status: 'PendingVerification' | 'Verified' | 'Registering' | 'Active' | 'Failed' | 'Released';
  isPrimary: boolean;
  expiresAt?: string | null;
  clientYearlyPrice: number;
  currency: string;
}

export interface StoreUsage {
  cycleStart: string;
  pageViews: number;
  pageViewLimit: number;
  orders: number;
  orderLimit: number;
}

export interface StorePricing {
  customDomainMonthlyFee: number;
  domainMarkupPercent: number;
  domainHandlingFee: number;
  subdomainRoot: string;
  storefrontTargetHost: string;
}

export interface OnlineStoreOverview {
  enabled: boolean;
  status?: 'Active' | 'Suspended' | 'Cancelled' | null;
  cancelAtCycleEnd: boolean;
  currentPlan?: StoreTrafficPlan | null;
  pendingPlan?: StoreTrafficPlan | null;
  nextChargeDate?: string | null;
  estimatedMonthlyTotal: number;
  pendingCharges: number;
  usage?: StoreUsage | null;
  domains: StoreDomain[];
  availablePlans: StoreTrafficPlan[];
  pricing: StorePricing;
}

export interface StoreDomainOffer {
  domain: string;
  available: boolean;
  registrarYearlyCost: number;
  clientYearlyPrice: number;
  currency: string;
}

export interface StoreSettings {
  storeName: string;
  description?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
  pickupInstructions?: string | null;
  bankTransferInstructions?: string | null;
  currency: string;
  storageId?: string | null;
  reservationHours: number;
  isOpen: boolean;
  cardProvider: 'None' | 'Redsys' | 'Test';
  redsysMerchantCode?: string | null;
  redsysTerminal?: string | null;
  redsysProduction: boolean;
  hasRedsysSecret: boolean;
  /** Write-only: sent to set or replace the Redsys key, never returned. */
  redsysSecret?: string | null;
}

export interface StoreImage {
  id: string;
  url: string;
  altText?: string | null;
  sortOrder: number;
}

export interface StoreCatalogItem {
  productForSaleId: string;
  storeProductId?: string | null;
  name: string;
  code: string;
  price: number;
  taxRate: number;
  stockTracked: boolean;
  availableStock?: number | null;
  published: boolean;
  title?: string | null;
  publicDescription?: string | null;
  sortOrder: number;
  maxPerOrder?: number | null;
  images: StoreImage[];
}

export interface StoreOrder {
  id: string;
  number: number;
  status: 'PendingPayment' | 'Confirmed' | 'Fulfilled' | 'Cancelled' | 'Expired';
  paymentMethod: 'PayOnPickup' | 'BankTransfer' | 'Card';
  customerName: string;
  customerEmail: string;
  customerPhone?: string | null;
  notes?: string | null;
  totalAmount: number;
  currency: string;
  createdAt: string;
  reservedUntil?: string | null;
  lines: { productName: string; quantity: number; unitPrice: number }[];
  shippingAddress?: string | null;
  billingName?: string | null;
  billingTaxId?: string | null;
  billingAddress?: string | null;
  shopCustomerId?: string | null;
  paidAt?: string | null;
  paymentResponseCode?: string | null;
}
