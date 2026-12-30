import React, { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { Link, Route, Routes, useLocation, useNavigate, useParams } from 'react-router-dom';
import { ShoppingCart, User } from 'lucide-react';
import type { StorefrontContext } from './context';
import {
  CardPaymentStart,
  OnlinePaymentMethod,
  OrderConfirmation,
  PublicProduct,
  PublicStore,
  storefrontApi,
} from './storefront.api';
import { SessionProvider, useSession } from './session';
import { LoginCallback, LoginPage } from './LoginPage';
import { AccountPage, AddressForm } from './AccountPage';

type Cart = Record<string, number>;

interface StoreState {
  tenant: string;
  /** Public URL of this storefront (origin plus base path), where the payment page sends the shopper back. */
  baseUrl: string;
  basePath: string;
  store: PublicStore;
  cart: Cart;
  setQuantity: (productId: string, quantity: number) => void;
  clearCart: () => void;
}

const StoreContext = createContext<StoreState | null>(null);
const useStore = (): StoreState => {
  const value = useContext(StoreContext);
  if (!value) throw new Error('Storefront context missing');
  return value;
};

const money = (value: number, currency: string) =>
  new Intl.NumberFormat('es-ES', { style: 'currency', currency }).format(value);

const Message: React.FC<{ children: React.ReactNode; error?: boolean }> = ({ children, error }) => (
  <div className={`max-w-xl mx-auto mt-16 p-6 rounded-lg text-center ${error ? 'bg-red-50 text-red-700' : 'bg-gray-50 text-gray-600'}`}>
    {children}
  </div>
);

export const StorefrontApp: React.FC<{ context: StorefrontContext }> = ({ context }) => {
  const [tenant, setTenant] = useState<string | null>(context.tenant);
  const [store, setStore] = useState<PublicStore | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [cart, setCart] = useState<Cart>({});

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const resolved = context.tenant ?? (await storefrontApi.resolveHost(context.host!)).tenantIdentifier;
        const info = await storefrontApi.store(resolved);
        if (cancelled) return;
        setTenant(resolved);
        setStore(info);
        document.title = info.storeName;
        const saved = localStorage.getItem(`cart:${resolved}`);
        setCart(saved ? (JSON.parse(saved) as Cart) : {});
      } catch (e) {
        if (!cancelled) setError(e instanceof Error ? e.message : 'Tienda no disponible');
      }
    })();
    return () => { cancelled = true; };
  }, [context]);

  const persist = useCallback((next: Cart) => {
    setCart(next);
    if (tenant) localStorage.setItem(`cart:${tenant}`, JSON.stringify(next));
  }, [tenant]);

  const state = useMemo<StoreState | null>(() => (tenant && store ? {
    tenant,
    baseUrl: `${window.location.origin}${context.basePath === '/' ? '' : context.basePath}`,
    basePath: context.basePath,
    store,
    cart,
    setQuantity: (productId, quantity) => {
      const next = { ...cart };
      if (quantity <= 0) delete next[productId];
      else next[productId] = quantity;
      persist(next);
    },
    clearCart: () => persist({}),
  } : null), [tenant, store, cart, persist, context.basePath]);

  if (error) return <Message error>{error === 'Not Found' ? 'Esta tienda no existe.' : error}</Message>;
  if (!state) return <Message>Cargando tienda...</Message>;

  const count = Object.values(cart).reduce((sum, q) => sum + q, 0);

  return (
    <StoreContext.Provider value={state}>
      <SessionProvider tenant={state.tenant}>
      <div className="min-h-screen bg-white text-gray-900">
        <header className="border-b border-gray-200">
          <div className="max-w-5xl mx-auto px-4 py-4 flex items-center justify-between">
            <Link to="/" className="text-xl font-bold">{state.store.storeName}</Link>
            <nav className="flex items-center gap-5">
              <AccountLink />
              <Link to="/cart" className="flex items-center gap-1.5 text-sm font-medium">
                <ShoppingCart size={20} />
                Carrito ({count})
              </Link>
            </nav>
          </div>
        </header>
        {!state.store.isOpen && (
          <div className="bg-amber-50 text-amber-800 text-center text-sm py-2">
            La tienda está cerrada temporalmente. Puedes ver el catálogo pero no hacer pedidos.
          </div>
        )}
        <main className="max-w-5xl mx-auto px-4 py-6">
          <Routes>
            <Route path="/" element={<Catalog />} />
            <Route path="/product/:id" element={<ProductDetail />} />
            <Route path="/cart" element={<CartPage />} />
            <Route path="/order/:token" element={<OrderPage />} />
            <Route path="/pay/test/:token" element={<TestPaymentPage />} />
            <Route path="/login" element={<LoginPage tenant={state.tenant} basePath={state.basePath} />} />
            <Route path="/login/callback" element={<LoginCallback />} />
            <Route path="/account" element={<AccountPage tenant={state.tenant} />} />
            <Route path="*" element={<Message>Página no encontrada.</Message>} />
          </Routes>
        </main>
        <footer className="border-t border-gray-200 text-center text-xs text-gray-500 py-4">
          {[state.store.contactEmail, state.store.contactPhone].filter(Boolean).join(' · ')}
          {state.store.showPoweredByBadge && <div className="mt-1">Powered by Opplat</div>}
        </footer>
      </div>
      </SessionProvider>
    </StoreContext.Provider>
  );
};

const AccountLink: React.FC = () => {
  const { customer, loading } = useSession();
  const location = useLocation();
  if (loading) return null;
  return customer ? (
    <Link to="/account" className="flex items-center gap-1.5 text-sm font-medium">
      <User size={18} />
      {customer.displayName.split(' ')[0]}
    </Link>
  ) : (
    <Link to="/login" state={{ from: location.pathname }} className="flex items-center gap-1.5 text-sm font-medium">
      <User size={18} />
      Iniciar sesión
    </Link>
  );
};

/** Takes the shopper to the card payment page: a form POST to the gateway, or a plain navigation for the simulated one. */
const goToPayment = (start: CardPaymentStart) => {
  if (start.kind === 'test') {
    window.location.assign(start.actionUrl);
    return;
  }

  const form = document.createElement('form');
  form.method = 'POST';
  form.action = start.actionUrl;
  Object.entries(start.fields).forEach(([name, value]) => {
    const field = document.createElement('input');
    field.type = 'hidden';
    field.name = name;
    field.value = value;
    form.appendChild(field);
  });
  document.body.appendChild(form);
  form.submit();
};

function useAsync<T>(load: () => Promise<T>, deps: React.DependencyList) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    let cancelled = false;
    setData(null);
    setError(null);
    load().then((d) => !cancelled && setData(d)).catch((e) => !cancelled && setError(e instanceof Error ? e.message : 'Error'));
    return () => { cancelled = true; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);
  return { data, error };
}

const ProductImage: React.FC<{ product: PublicProduct; className?: string }> = ({ product, className }) => (
  <div className={`bg-gray-100 overflow-hidden flex items-center justify-center text-gray-400 ${className ?? ''}`}>
    {product.images[0]
      ? <img src={product.images[0].url} alt={product.images[0].altText ?? product.name} className="w-full h-full object-cover" />
      : 'Sin imagen'}
  </div>
);

const Catalog: React.FC = () => {
  const { tenant, store } = useStore();
  const { data, error } = useAsync(() => storefrontApi.products(tenant), [tenant]);

  if (error) return <Message error>{error}</Message>;
  if (!data) return <Message>Cargando productos...</Message>;
  if (data.length === 0) return <Message>Todavía no hay productos publicados.</Message>;

  return (
    <div>
      {store.description && <p className="text-gray-600 mb-6">{store.description}</p>}
      <div className="grid grid-cols-2 md:grid-cols-3 gap-4">
        {data.map((product) => (
          <Link key={product.id} to={`/product/${product.id}`} className="border border-gray-200 rounded-lg overflow-hidden hover:shadow-md transition">
            <ProductImage product={product} className="aspect-square" />
            <div className="p-3">
              <p className="font-medium">{product.name}</p>
              <p className="text-sm text-gray-600">{money(product.price, product.currency)}</p>
              {!product.inStock && <p className="text-xs text-red-600 mt-1">Agotado</p>}
            </div>
          </Link>
        ))}
      </div>
    </div>
  );
};

const ProductDetail: React.FC = () => {
  const { id } = useParams();
  const { tenant, store, cart, setQuantity } = useStore();
  const navigate = useNavigate();
  const [quantity, setQty] = useState(1);
  const { data, error } = useAsync(() => storefrontApi.product(tenant, id!), [tenant, id]);

  if (error) return <Message error>{error}</Message>;
  if (!data) return <Message>Cargando...</Message>;

  const max = Math.max(1, data.maxQuantity);
  return (
    <div className="grid md:grid-cols-2 gap-8">
      <div>
        <ProductImage product={data} className="aspect-square rounded-lg" />
        {data.images.length > 1 && (
          <div className="flex gap-2 mt-2">
            {data.images.slice(1).map((img) => (
              <img key={img.url} src={img.url} alt={img.altText ?? data.name} className="w-16 h-16 object-cover rounded" />
            ))}
          </div>
        )}
      </div>
      <div>
        <h1 className="text-2xl font-bold">{data.name}</h1>
        <p className="text-xl mt-2">{money(data.price, data.currency)}</p>
        {data.description && <p className="text-gray-600 mt-4 whitespace-pre-line">{data.description}</p>}
        {data.inStock ? (
          <div className="mt-6 flex items-center gap-3">
            <input
              type="number"
              min={1}
              max={max}
              value={quantity}
              onChange={(e) => setQty(Math.min(max, Math.max(1, Number(e.target.value) || 1)))}
              className="w-20 border border-gray-300 rounded px-2 py-1.5"
            />
            <button
              className="bg-gray-900 text-white rounded px-4 py-2 disabled:opacity-50"
              disabled={!store.isOpen}
              onClick={() => {
                setQuantity(data.id, Math.min(max, (cart[data.id] ?? 0) + quantity));
                navigate('/cart');
              }}
            >
              Añadir al carrito
            </button>
          </div>
        ) : <p className="mt-6 text-red-600">Agotado</p>}
      </div>
    </div>
  );
};

const CartPage: React.FC = () => {
  const { tenant, store, baseUrl, cart, setQuantity, clearCart } = useStore();
  const { customer, token, loading: sessionLoading, refresh } = useSession();
  const navigate = useNavigate();
  const { data: products, error } = useAsync(() => storefrontApi.products(tenant), [tenant]);
  const [form, setForm] = useState({ name: '', email: '', phone: '', notes: '' });
  const [payment, setPayment] = useState<OnlinePaymentMethod>('PayOnPickup');
  const [shippingId, setShippingId] = useState('');
  const [billingId, setBillingId] = useState('');
  const [invoice, setInvoice] = useState(false);
  const [savedCardId, setSavedCardId] = useState('');
  const [saveCard, setSaveCard] = useState(false);
  const [addingAddress, setAddingAddress] = useState<'Shipping' | 'Billing' | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const prefilled = useRef<string | null>(null);

  // A signed-in shopper starts with their saved contact data and default addresses and card.
  useEffect(() => {
    if (!customer || prefilled.current === customer.id) return;
    prefilled.current = customer.id;
    setForm((f) => ({ ...f, name: f.name || customer.displayName, email: f.email || customer.email, phone: f.phone || (customer.phone ?? '') }));
    setShippingId(customer.addresses.find((a) => a.kind === 'Shipping' && a.isDefault)?.id ?? '');
    setBillingId(customer.addresses.find((a) => a.kind === 'Billing' && a.isDefault)?.id ?? '');
    setSavedCardId(customer.paymentMethods.find((c) => c.isDefault && !c.expired)?.id ?? '');
  }, [customer]);

  if (error) return <Message error>{error}</Message>;
  if (!products || sessionLoading) return <Message>Cargando...</Message>;

  const lines = Object.entries(cart)
    .map(([id, quantity]) => ({ product: products.find((p) => p.id === id), quantity }))
    .filter((l): l is { product: PublicProduct; quantity: number } => !!l.product);
  const total = lines.reduce((sum, l) => sum + l.product.price * l.quantity, 0);

  if (lines.length === 0) return <Message>Tu carrito está vacío. <Link to="/" className="underline">Ver productos</Link></Message>;

  const shippingAddresses = customer?.addresses.filter((a) => a.kind === 'Shipping') ?? [];
  const billingAddresses = customer?.addresses.filter((a) => a.kind === 'Billing') ?? [];
  const usableCards = customer?.paymentMethods.filter((c) => !c.expired) ?? [];
  const canInvoice = !!customer?.taxProfile && billingAddresses.length > 0;

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    setSubmitError(null);
    try {
      const order: OrderConfirmation = await storefrontApi.placeOrder(tenant, {
        customerName: form.name.trim(),
        customerEmail: form.email.trim(),
        customerPhone: form.phone.trim() || undefined,
        notes: form.notes.trim() || undefined,
        paymentMethod: payment,
        lines: lines.map((l) => ({ productId: l.product.id, quantity: l.quantity })),
        shippingAddressId: shippingId || undefined,
        billingAddressId: invoice ? billingId || undefined : undefined,
        requestInvoice: invoice || undefined,
      }, token);
      clearCart();
      if (payment === 'Card') {
        try {
          goToPayment(await storefrontApi.payOrder(tenant, order.token, {
            returnBaseUrl: baseUrl,
            savedPaymentMethodId: savedCardId || undefined,
            saveCard: !savedCardId && saveCard,
          }, token));
          return;
        } catch {
          // The order exists and keeps its stock for a while: the order page lets the shopper retry the payment.
        }
      }

      navigate(`/order/${order.token}`);
    } catch (err) {
      setSubmitError(err instanceof Error ? err.message : 'No se pudo realizar el pedido');
    } finally {
      setSubmitting(false);
    }
  };

  const input = 'w-full border border-gray-300 rounded px-3 py-2';
  const addressLabel = (a: { label?: string | null; line1: string; city: string }) => `${a.label ? `${a.label} · ` : ''}${a.line1}, ${a.city}`;
  return (
    <div className="grid md:grid-cols-2 gap-8">
      <div>
        <h1 className="text-xl font-bold mb-4">Carrito</h1>
        <ul className="divide-y divide-gray-200">
          {lines.map(({ product, quantity }) => (
            <li key={product.id} className="py-3 flex items-center gap-3">
              <ProductImage product={product} className="w-14 h-14 rounded text-[10px]" />
              <div className="flex-1">
                <p className="font-medium">{product.name}</p>
                <p className="text-sm text-gray-600">{money(product.price, product.currency)}</p>
              </div>
              <input
                type="number"
                min={1}
                max={Math.max(1, product.maxQuantity)}
                value={quantity}
                onChange={(e) => setQuantity(product.id, Math.min(Math.max(1, product.maxQuantity), Number(e.target.value) || 1))}
                className="w-16 border border-gray-300 rounded px-2 py-1"
              />
              <button type="button" className="text-sm text-red-600" onClick={() => setQuantity(product.id, 0)}>Quitar</button>
            </li>
          ))}
        </ul>
        <p className="text-right text-lg font-semibold mt-4">Total: {money(total, store.currency)}</p>
      </div>

      <form onSubmit={(e) => void submit(e)} className="flex flex-col gap-3">
        <h2 className="text-xl font-bold">Tus datos</h2>
        {!customer && (
          <p className="text-sm bg-gray-50 rounded p-3">
            <Link to="/login" state={{ from: '/cart' }} className="underline font-medium">Inicia sesión</Link>{' '}
            para usar tus direcciones, datos de facturación y tarjetas guardadas, o continúa como invitado.
          </p>
        )}
        <input className={input} placeholder="Nombre *" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <input className={input} type="email" placeholder="Email *" required value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
        <input className={input} placeholder="Teléfono" value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} />

        {customer && (
          <fieldset className="flex flex-col gap-2 text-sm">
            <legend className="font-medium mb-1">Dirección de envío</legend>
            <select className={input} value={shippingId} onChange={(e) => setShippingId(e.target.value)}>
              <option value="">Sin envío (recogida en tienda)</option>
              {shippingAddresses.map((a) => <option key={a.id} value={a.id}>{addressLabel(a)}</option>)}
            </select>
            {addingAddress === null && (
              <button type="button" className="self-start underline" onClick={() => setAddingAddress('Shipping')}>Añadir dirección de envío</button>
            )}
          </fieldset>
        )}

        <textarea className={input} rows={2} placeholder="Notas" value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />

        {customer && (
          <fieldset className="flex flex-col gap-2 text-sm">
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={invoice} disabled={!canInvoice} onChange={(e) => setInvoice(e.target.checked)} /> Solicitar factura
            </label>
            {!canInvoice && (
              <span className="text-xs text-gray-500">
                Para pedir factura guarda tus <Link to="/account" className="underline">datos fiscales</Link> y una dirección de facturación.
                {customer.taxProfile && billingAddresses.length === 0 && (
                  <button type="button" className="ml-1 underline" onClick={() => setAddingAddress('Billing')}>Añadir dirección de facturación</button>
                )}
              </span>
            )}
            {invoice && (
              <select className={input} required value={billingId} onChange={(e) => setBillingId(e.target.value)}>
                <option value="">Elige la dirección de facturación</option>
                {billingAddresses.map((a) => <option key={a.id} value={a.id}>{addressLabel(a)}</option>)}
              </select>
            )}
          </fieldset>
        )}

        <fieldset className="flex flex-col gap-1.5 text-sm">
          <legend className="font-medium mb-1">Forma de pago</legend>
          {store.cardPaymentsEnabled && (
            <label className="flex items-center gap-2">
              <input type="radio" checked={payment === 'Card'} onChange={() => setPayment('Card')} /> Tarjeta (pago online)
            </label>
          )}
          <label className="flex items-center gap-2">
            <input type="radio" checked={payment === 'PayOnPickup'} onChange={() => setPayment('PayOnPickup')} /> Pagar al recoger
          </label>
          <label className="flex items-center gap-2">
            <input type="radio" checked={payment === 'BankTransfer'} onChange={() => setPayment('BankTransfer')} /> Transferencia bancaria
          </label>
          {payment === 'Card' && customer && (
            <div className="ml-6 flex flex-col gap-1.5">
              {usableCards.length > 0 && (
                <select className={input} value={savedCardId} onChange={(e) => setSavedCardId(e.target.value)}>
                  <option value="">Usar otra tarjeta</option>
                  {usableCards.map((c) => (
                    <option key={c.id} value={c.id}>{(c.brand ?? 'Tarjeta')} •••• {c.last4} · {String(c.expMonth).padStart(2, '0')}/{c.expYear}</option>
                  ))}
                </select>
              )}
              {!savedCardId && (
                <label className="flex items-center gap-2">
                  <input type="checkbox" checked={saveCard} onChange={(e) => setSaveCard(e.target.checked)} /> Guardar esta tarjeta para próximas compras
                </label>
              )}
            </div>
          )}
          {payment === 'Card' && <span className="ml-6 text-xs text-gray-500">Serás redirigido a la pasarela de pago segura del banco. No guardamos el número de tu tarjeta.</span>}
        </fieldset>

        {addingAddress && customer && token && (
          <div className="border border-gray-200 rounded p-3">
            <AddressForm
              initial={{
                kind: addingAddress, label: '', recipientName: customer.displayName, company: '', line1: '', line2: '', postalCode: '',
                city: '', region: '', countryCode: 'ES', phone: customer.phone ?? '', isDefault: false,
              }}
              onCancel={() => setAddingAddress(null)}
              onSave={async (address) => {
                const saved = await storefrontApi.saveAddress(tenant, token, address);
                await refresh();
                if (saved.kind === 'Shipping') setShippingId(saved.id);
                else setBillingId(saved.id);
                setAddingAddress(null);
              }}
            />
          </div>
        )}

        {submitError && <p className="text-sm text-red-600">{submitError}</p>}
        <button className="bg-gray-900 text-white rounded px-4 py-2 disabled:opacity-50" disabled={submitting || !store.isOpen}>
          {submitting ? 'Enviando...' : payment === 'Card' ? 'Pagar ahora' : 'Realizar pedido'}
        </button>
      </form>
    </div>
  );
};

const OrderPage: React.FC = () => {
  const { token } = useParams();
  const { tenant, baseUrl } = useStore();
  const { token: sessionToken } = useSession();
  const location = useLocation();
  const [order, setOrder] = useState<OrderConfirmation | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [paying, setPaying] = useState(false);
  const [payError, setPayError] = useState<string | null>(null);
  const cancelled = new URLSearchParams(location.search).get('payment') === 'cancelled';

  const load = useCallback(() => storefrontApi.order(tenant, token!).then(setOrder), [tenant, token]);

  useEffect(() => {
    load().catch((e: Error) => setError(e.message));
  }, [load]);

  // The bank confirms the payment to the server a moment after the shopper comes back, so wait for it.
  const awaiting = order?.paymentMethod === 'Card' && order.status === 'PendingPayment' && !order.paymentDeclined && !cancelled;
  useEffect(() => {
    if (!awaiting) return undefined;
    const timer = window.setInterval(() => { void load().catch(() => undefined); }, 3000);
    return () => window.clearInterval(timer);
  }, [awaiting, load]);

  if (error) return <Message error>{error}</Message>;
  if (!order) return <Message>Cargando pedido...</Message>;

  const retryPayment = async () => {
    setPaying(true);
    setPayError(null);
    try {
      goToPayment(await storefrontApi.payOrder(tenant, order.token, { returnBaseUrl: baseUrl }, sessionToken));
    } catch (e) {
      setPayError(e instanceof Error ? e.message : 'No se pudo iniciar el pago');
      setPaying(false);
    }
  };

  const isCard = order.paymentMethod === 'Card';
  const unpaid = isCard && order.status === 'PendingPayment';
  const statusText: Record<string, string> = {
    PendingPayment: 'Pendiente de pago', Confirmed: 'Confirmado', Fulfilled: 'Entregado', Cancelled: 'Cancelado', Expired: 'Caducado',
  };

  return (
    <div className="max-w-xl mx-auto">
      <h1 className="text-2xl font-bold">Pedido #{order.number}</h1>
      {isCard && order.status === 'Confirmed' && (
        <p className="mt-3 p-3 rounded bg-green-50 text-green-800 text-sm">¡Pago recibido! Tu pedido está confirmado.</p>
      )}
      {unpaid && awaiting && <p className="mt-3 p-3 rounded bg-gray-50 text-gray-700 text-sm">Esperando la confirmación de tu banco...</p>}
      {unpaid && (order.paymentDeclined || cancelled) && (
        <p className="mt-3 p-3 rounded bg-red-50 text-red-700 text-sm">
          {order.paymentDeclined ? 'El pago fue rechazado.' : 'El pago no se completó.'} Puedes intentarlo de nuevo mientras dure la reserva.
        </p>
      )}
      <p className="mt-3 text-gray-600">Estado: <span className="font-medium">{statusText[order.status] ?? order.status}</span></p>
      <p className="mt-1">Total: {money(order.total, order.currency)}</p>
      {order.reservedUntil && (
        <p className="mt-1 text-sm text-gray-600">Reservado hasta {new Date(order.reservedUntil).toLocaleString('es-ES')}</p>
      )}
      {order.paymentInstructions && (
        <div className="mt-4 p-4 bg-gray-50 rounded whitespace-pre-line text-sm">{order.paymentInstructions}</div>
      )}
      {unpaid && (
        <div className="mt-4">
          {payError && <p className="text-sm text-red-600 mb-2">{payError}</p>}
          <button className="bg-gray-900 text-white rounded px-4 py-2 disabled:opacity-50" disabled={paying} onClick={() => void retryPayment()}>
            {paying ? 'Redirigiendo...' : 'Pagar con tarjeta'}
          </button>
        </div>
      )}
      <p className="mt-6 text-sm text-gray-500">Guarda esta página para consultar el estado de tu pedido.</p>
      <Link to="/" className="inline-block mt-4 underline">Volver a la tienda</Link>
    </div>
  );
};

/** Stand-in for the bank's payment page when the store uses the simulated provider (development and demos). */
const TestPaymentPage: React.FC = () => {
  const { token } = useParams();
  const { tenant } = useStore();
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const finish = async (approve: boolean) => {
    setBusy(true);
    setError(null);
    try {
      await storefrontApi.simulatePayment(tenant, token!, approve);
      navigate(`/order/${token}${approve ? '' : '?payment=cancelled'}`);
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo completar el pago');
      setBusy(false);
    }
  };

  return (
    <div className="max-w-sm mx-auto mt-8 border border-dashed border-gray-300 rounded-lg p-6 flex flex-col gap-3 text-center">
      <h1 className="text-lg font-bold">Pasarela de pago de prueba</h1>
      <p className="text-sm text-gray-600">Esta tienda usa un pago simulado. No se realiza ningún cargo real.</p>
      {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
      <button className="bg-green-600 text-white rounded px-4 py-2 disabled:opacity-50" disabled={busy} onClick={() => void finish(true)}>Pagar</button>
      <button className="border border-gray-300 rounded px-4 py-2 disabled:opacity-50" disabled={busy} onClick={() => void finish(false)}>Rechazar pago</button>
    </div>
  );
};
