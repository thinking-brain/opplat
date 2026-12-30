import React, { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { Address, AddressInput, MyOrder, storefrontApi, TaxProfile } from './storefront.api';
import { useSession } from './session';

const money = (value: number, currency: string) =>
  new Intl.NumberFormat('es-ES', { style: 'currency', currency }).format(value);

const input = 'w-full border border-gray-300 rounded px-3 py-2';
const primary = 'bg-gray-900 text-white rounded px-4 py-2 disabled:opacity-50';

const orderStatus: Record<string, string> = {
  PendingPayment: 'Pendiente de pago',
  Confirmed: 'Confirmado',
  Fulfilled: 'Entregado',
  Cancelled: 'Cancelado',
  Expired: 'Caducado',
};

const Section: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => (
  <section className="border border-gray-200 rounded-lg p-4 flex flex-col gap-3">
    <h2 className="font-semibold">{title}</h2>
    {children}
  </section>
);

const emptyAddress = (kind: 'Shipping' | 'Billing', name: string): AddressInput => ({
  kind, label: '', recipientName: name, company: '', line1: '', line2: '', postalCode: '', city: '', region: '', countryCode: 'ES', phone: '', isDefault: false,
});

export const AddressForm: React.FC<{
  initial: AddressInput;
  onSave: (address: AddressInput) => Promise<void>;
  onCancel?: () => void;
}> = ({ initial, onSave, onCancel }) => {
  const [form, setForm] = useState(initial);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const set = <K extends keyof AddressInput>(key: K, value: AddressInput[K]) => setForm({ ...form, [key]: value });

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await onSave({ ...form, countryCode: form.countryCode.toUpperCase() });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'No se pudo guardar la dirección');
    } finally {
      setSaving(false);
    }
  };

  return (
    <form onSubmit={(e) => void submit(e)} className="grid gap-2 md:grid-cols-2">
      {error && <p role="alert" className="md:col-span-2 text-sm text-red-600">{error}</p>}
      <select className={input} value={form.kind} onChange={(e) => set('kind', e.target.value as AddressInput['kind'])}>
        <option value="Shipping">Dirección de envío</option>
        <option value="Billing">Dirección de facturación</option>
      </select>
      <input className={input} placeholder="Etiqueta (Casa, Oficina...)" value={form.label ?? ''} onChange={(e) => set('label', e.target.value)} />
      <input className={input} placeholder="Nombre del destinatario *" required value={form.recipientName} onChange={(e) => set('recipientName', e.target.value)} />
      <input className={input} placeholder="Empresa" value={form.company ?? ''} onChange={(e) => set('company', e.target.value)} />
      <input className={`${input} md:col-span-2`} placeholder="Dirección *" required value={form.line1} onChange={(e) => set('line1', e.target.value)} />
      <input className={`${input} md:col-span-2`} placeholder="Piso, puerta..." value={form.line2 ?? ''} onChange={(e) => set('line2', e.target.value)} />
      <input className={input} placeholder="Código postal *" required value={form.postalCode} onChange={(e) => set('postalCode', e.target.value)} />
      <input className={input} placeholder="Ciudad *" required value={form.city} onChange={(e) => set('city', e.target.value)} />
      <input className={input} placeholder="Provincia / región" value={form.region ?? ''} onChange={(e) => set('region', e.target.value)} />
      <input className={input} placeholder="País (ES) *" required maxLength={2} value={form.countryCode} onChange={(e) => set('countryCode', e.target.value)} />
      <input className={input} placeholder="Teléfono" value={form.phone ?? ''} onChange={(e) => set('phone', e.target.value)} />
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={form.isDefault} onChange={(e) => set('isDefault', e.target.checked)} /> Predeterminada
      </label>
      <div className="md:col-span-2 flex gap-2">
        <button className={primary} disabled={saving}>{saving ? 'Guardando...' : 'Guardar dirección'}</button>
        {onCancel && <button type="button" className="px-4 py-2" onClick={onCancel}>Cancelar</button>}
      </div>
    </form>
  );
};

export const TaxForm: React.FC<{
  initial: TaxProfile;
  onSave: (tax: TaxProfile) => Promise<void>;
}> = ({ initial, onSave }) => {
  const [form, setForm] = useState(initial);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSaved(false);
    try {
      await onSave({ ...form, countryCode: form.countryCode.toUpperCase() });
      setSaved(true);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'No se pudieron guardar los datos');
    }
  };

  return (
    <form onSubmit={(e) => void submit(e)} className="grid gap-2 md:grid-cols-2">
      {error && <p role="alert" className="md:col-span-2 text-sm text-red-600">{error}</p>}
      {saved && <p className="md:col-span-2 text-sm text-green-700">Datos guardados.</p>}
      <input className={input} placeholder="Razón social / nombre *" required value={form.legalName} onChange={(e) => setForm({ ...form, legalName: e.target.value })} />
      <input className={input} placeholder="NIF / CIF / VAT *" required value={form.taxId} onChange={(e) => setForm({ ...form, taxId: e.target.value })} />
      <input className={input} placeholder="País (ES) *" required maxLength={2} value={form.countryCode} onChange={(e) => setForm({ ...form, countryCode: e.target.value })} />
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={form.isBusiness} onChange={(e) => setForm({ ...form, isBusiness: e.target.checked })} /> Soy empresa o autónomo
      </label>
      <div className="md:col-span-2"><button className={primary}>Guardar datos fiscales</button></div>
    </form>
  );
};

export const emptyTax: TaxProfile = { legalName: '', taxId: '', countryCode: 'ES', isBusiness: false };

export const AccountPage: React.FC<{ tenant: string }> = ({ tenant }) => {
  const { customer, token, loading, setCustomer, signOut, refresh } = useSession();
  const navigate = useNavigate();
  const [orders, setOrders] = useState<MyOrder[] | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const [editing, setEditing] = useState<Address | 'new' | null>(null);
  const [profile, setProfile] = useState({ displayName: '', phone: '' });

  useEffect(() => {
    if (customer) setProfile({ displayName: customer.displayName, phone: customer.phone ?? '' });
  }, [customer?.id]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (token) storefrontApi.myOrders(tenant, token).then(setOrders).catch(() => setOrders([]));
  }, [tenant, token]);

  const run = useCallback(async (action: () => Promise<unknown>, failure: string, success?: string) => {
    setMessage(null);
    try {
      await action();
      await refresh();
      if (success) setMessage({ ok: true, text: success });
    } catch (e) {
      setMessage({ ok: false, text: e instanceof Error ? e.message : failure });
    }
  }, [refresh]);

  if (loading) return <p className="text-center text-gray-500 mt-16">Cargando...</p>;
  if (!customer || !token) return <Navigate to="/login" replace state={{ from: '/account' }} />;

  return (
    <div className="max-w-3xl mx-auto flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold">Mi cuenta</h1>
        <button className="text-sm underline" onClick={() => { signOut(); navigate('/'); }}>Cerrar sesión</button>
      </div>
      {message && (
        <p role="alert" className={`text-sm rounded p-2 ${message.ok ? 'text-green-700 bg-green-50' : 'text-red-600 bg-red-50'}`}>{message.text}</p>
      )}

      <Section title="Datos personales">
        <form
          className="grid gap-2 md:grid-cols-2"
          onSubmit={(e) => {
            e.preventDefault();
            void run(async () => setCustomer(await storefrontApi.updateProfile(tenant, token, {
              displayName: profile.displayName.trim(), phone: profile.phone.trim() || undefined,
            })), 'No se pudo actualizar', 'Datos guardados.');
          }}
        >
          <input className={`${input} bg-gray-50`} value={customer.email} disabled aria-label="Email" />
          <input className={input} placeholder="Nombre *" required value={profile.displayName} onChange={(e) => setProfile({ ...profile, displayName: e.target.value })} />
          <input className={input} placeholder="Teléfono" value={profile.phone} onChange={(e) => setProfile({ ...profile, phone: e.target.value })} />
          <div><button className={primary}>Guardar</button></div>
        </form>
      </Section>

      <Section title="Direcciones de envío y facturación">
        {customer.addresses.length === 0 && editing === null && <p className="text-sm text-gray-500">Todavía no tienes direcciones guardadas.</p>}
        <ul className="flex flex-col gap-2">
          {customer.addresses.map((a) => (
            <li key={a.id} className="border border-gray-200 rounded p-3 text-sm flex justify-between gap-3">
              <div>
                <p className="font-medium">
                  {a.kind === 'Shipping' ? 'Envío' : 'Facturación'}{a.label ? ` · ${a.label}` : ''}
                  {a.isDefault && <span className="ml-2 text-xs bg-gray-100 rounded px-1.5 py-0.5">Predeterminada</span>}
                </p>
                <p className="text-gray-600">
                  {[a.recipientName, a.company, a.line1, a.line2, `${a.postalCode} ${a.city}`, a.region, a.countryCode].filter(Boolean).join(', ')}
                </p>
              </div>
              <div className="flex gap-3 shrink-0">
                <button className="text-blue-600" onClick={() => setEditing(a)}>Editar</button>
                <button
                  className="text-red-600"
                  onClick={() => void run(() => storefrontApi.deleteAddress(tenant, token, a.id), 'No se pudo eliminar')}
                >
                  Eliminar
                </button>
              </div>
            </li>
          ))}
        </ul>
        {editing === null
          ? <button className="self-start text-sm underline" onClick={() => setEditing('new')}>Añadir dirección</button>
          : (
            <AddressForm
              key={editing === 'new' ? 'new' : editing.id}
              initial={editing === 'new' ? emptyAddress('Shipping', customer.displayName) : { ...editing }}
              onCancel={() => setEditing(null)}
              onSave={async (address) => {
                await storefrontApi.saveAddress(tenant, token, address, editing === 'new' ? undefined : editing.id);
                await refresh();
                setEditing(null);
              }}
            />
          )}
      </Section>

      <Section title="Datos fiscales (para facturas)">
        <TaxForm
          key={customer.taxProfile?.taxId ?? 'none'}
          initial={customer.taxProfile ?? emptyTax}
          onSave={async (tax) => setCustomer(await storefrontApi.saveTax(tenant, token, tax))}
        />
        {customer.taxProfile && (
          <button className="self-start text-sm text-red-600" onClick={() => void run(async () => setCustomer(await storefrontApi.deleteTax(tenant, token)), 'No se pudo eliminar')}>
            Eliminar datos fiscales
          </button>
        )}
      </Section>

      <Section title="Tarjetas guardadas">
        {customer.paymentMethods.length === 0 && (
          <p className="text-sm text-gray-500">Puedes guardar una tarjeta al pagar tu próximo pedido. Nunca almacenamos el número completo.</p>
        )}
        <ul className="flex flex-col gap-2">
          {customer.paymentMethods.map((card) => (
            <li key={card.id} className="border border-gray-200 rounded p-3 text-sm flex justify-between gap-3">
              <div>
                <p className="font-medium capitalize">
                  {card.brand ?? 'Tarjeta'} •••• {card.last4}
                  {card.isDefault && <span className="ml-2 text-xs bg-gray-100 rounded px-1.5 py-0.5 normal-case">Predeterminada</span>}
                  {card.expired && <span className="ml-2 text-xs bg-red-50 text-red-700 rounded px-1.5 py-0.5 normal-case">Caducada</span>}
                </p>
                <p className="text-gray-600">Caduca {String(card.expMonth).padStart(2, '0')}/{card.expYear}</p>
              </div>
              <div className="flex gap-3 shrink-0">
                {!card.isDefault && (
                  <button className="text-blue-600" onClick={() => void run(() => storefrontApi.setDefaultCard(tenant, token, card.id), 'No se pudo actualizar')}>
                    Predeterminada
                  </button>
                )}
                <button className="text-red-600" onClick={() => void run(() => storefrontApi.deleteCard(tenant, token, card.id), 'No se pudo eliminar')}>
                  Eliminar
                </button>
              </div>
            </li>
          ))}
        </ul>
      </Section>

      <Section title="Mis pedidos">
        {orders === null && <p className="text-sm text-gray-500">Cargando...</p>}
        {orders?.length === 0 && <p className="text-sm text-gray-500">Todavía no has hecho pedidos.</p>}
        <ul className="divide-y divide-gray-200 text-sm">
          {orders?.map((o) => (
            <li key={o.id} className="py-2 flex justify-between">
              <span>#{o.number} · {new Date(o.createdAt).toLocaleDateString('es-ES')} · {orderStatus[o.status] ?? o.status}</span>
              <span>{money(o.totalAmount, o.currency)}</span>
            </li>
          ))}
        </ul>
      </Section>

      <Section title="Privacidad">
        <p className="text-sm text-gray-600">Si eliminas tu cuenta borramos tus datos guardados. Los pedidos realizados se conservan sin vincularse a tu cuenta.</p>
        <button
          className="self-start text-sm text-red-600"
          onClick={() => {
            if (!window.confirm('¿Eliminar tu cuenta y todos tus datos guardados?')) return;
            void run(async () => { await storefrontApi.deleteAccount(tenant, token); signOut(); navigate('/'); }, 'No se pudo eliminar la cuenta');
          }}
        >
          Eliminar mi cuenta
        </button>
      </Section>
      <Link to="/" className="text-sm underline self-start">Volver a la tienda</Link>
    </div>
  );
};
