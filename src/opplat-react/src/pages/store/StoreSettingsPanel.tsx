import React, { useEffect, useState } from 'react';
import { inventoryApi } from '../../api/inventory.api';
import { storeApi, storeErrorMessage } from '../../api/store.api';
import { LoadingSpinner } from '../../components/LoadingSpinner';
import type { Warehouse } from '../../types';
import type { StoreSettings } from '../../types/store';

const empty: StoreSettings = {
  storeName: '',
  description: '',
  contactEmail: '',
  contactPhone: '',
  pickupInstructions: '',
  bankTransferInstructions: '',
  currency: 'EUR',
  storageId: null,
  reservationHours: 48,
  isOpen: false,
  cardProvider: 'None',
  redsysMerchantCode: '',
  redsysTerminal: '001',
  redsysProduction: false,
  hasRedsysSecret: false,
  redsysSecret: '',
};

export const StoreSettingsPanel: React.FC = () => {
  const [settings, setSettings] = useState<StoreSettings>(empty);
  const [warehouses, setWarehouses] = useState<Warehouse[]>([]);
  const [loading, setLoading] = useState(true);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);

  useEffect(() => {
    Promise.all([storeApi.getSettings(), inventoryApi.listWarehouses()])
      .then(([s, w]) => {
        setSettings({ ...empty, ...s });
        setWarehouses(w.data);
      })
      .catch((e) => setMessage({ ok: false, text: storeErrorMessage(e, 'No se pudieron cargar los ajustes') }))
      .finally(() => setLoading(false));
  }, []);

  const save = async () => {
    setMessage(null);
    try {
      setSettings({ ...empty, ...(await storeApi.saveSettings(settings)), redsysSecret: '' });
      setMessage({ ok: true, text: 'Ajustes guardados.' });
    } catch (e) {
      setMessage({ ok: false, text: storeErrorMessage(e, 'No se pudieron guardar los ajustes') });
    }
  };

  const field = <K extends keyof StoreSettings>(key: K, value: StoreSettings[K]) => setSettings({ ...settings, [key]: value });

  if (loading) return <LoadingSpinner />;

  return (
    <div className="card flex flex-col gap-3 max-w-2xl">
      {message && (
        <p role="alert" className={`text-sm rounded p-2 ${message.ok ? 'text-green-700 bg-green-50' : 'text-red-600 bg-red-50'}`}>
          {message.text}
        </p>
      )}
      <input className="input-field" placeholder="Nombre de la tienda" value={settings.storeName} onChange={(e) => field('storeName', e.target.value)} />
      <textarea className="input-field" rows={3} placeholder="Descripción" value={settings.description ?? ''} onChange={(e) => field('description', e.target.value)} />
      <div className="grid gap-2 md:grid-cols-2">
        <input className="input-field" type="email" placeholder="Email de contacto" value={settings.contactEmail ?? ''} onChange={(e) => field('contactEmail', e.target.value)} />
        <input className="input-field" placeholder="Teléfono" value={settings.contactPhone ?? ''} onChange={(e) => field('contactPhone', e.target.value)} />
      </div>
      <label className="text-sm">
        Almacén que abastece la tienda
        <select className="input-field mt-1" value={settings.storageId ?? ''} onChange={(e) => field('storageId', e.target.value || null)}>
          <option value="">Todos los almacenes</option>
          {warehouses.map((w) => (
            <option key={w.id} value={w.id}>{w.description || w.code}</option>
          ))}
        </select>
        <span className="text-xs text-gray-500">Solo se vende lo que hay en stock en este almacén.</span>
      </label>
      <textarea className="input-field" rows={2} placeholder="Instrucciones de recogida" value={settings.pickupInstructions ?? ''} onChange={(e) => field('pickupInstructions', e.target.value)} />
      <textarea className="input-field" rows={2} placeholder="Instrucciones de transferencia bancaria" value={settings.bankTransferInstructions ?? ''} onChange={(e) => field('bankTransferInstructions', e.target.value)} />
      <label className="text-sm">
        Horas que se reserva el stock en pedidos por transferencia
        <input className="input-field mt-1" type="number" min={1} max={168} value={settings.reservationHours} onChange={(e) => field('reservationHours', Number(e.target.value))} />
      </label>
      <fieldset className="flex flex-col gap-2 border border-gray-200 rounded p-3">
        <legend className="text-sm font-medium px-1">Pago con tarjeta online</legend>
        <select className="input-field" value={settings.cardProvider} onChange={(e) => field('cardProvider', e.target.value as StoreSettings['cardProvider'])}>
          <option value="None">Desactivado</option>
          <option value="Redsys">Redsys (tu propio TPV virtual)</option>
          <option value="Test">Pago simulado (solo pruebas)</option>
        </select>
        {settings.cardProvider === 'Redsys' && (
          <>
            <p className="text-xs text-gray-500">
              El dinero va directamente a tu cuenta: usa los datos de tu TPV virtual. La URL de notificación que debes registrar la gestiona Opplat.
            </p>
            <div className="grid gap-2 md:grid-cols-2">
              <input className="input-field" placeholder="Código de comercio (FUC)" value={settings.redsysMerchantCode ?? ''} onChange={(e) => field('redsysMerchantCode', e.target.value)} />
              <input className="input-field" placeholder="Terminal" value={settings.redsysTerminal ?? ''} onChange={(e) => field('redsysTerminal', e.target.value)} />
            </div>
            <input
              className="input-field"
              type="password"
              autoComplete="new-password"
              placeholder={settings.hasRedsysSecret ? 'Clave secreta guardada (escribe una nueva para cambiarla)' : 'Clave secreta (base64) del TPV'}
              value={settings.redsysSecret ?? ''}
              onChange={(e) => field('redsysSecret', e.target.value)}
            />
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={settings.redsysProduction} onChange={(e) => field('redsysProduction', e.target.checked)} />
              Entorno real (desmarcado = entorno de pruebas de Redsys)
            </label>
          </>
        )}
        {settings.cardProvider === 'Test' && <p className="text-xs text-gray-500">Los clientes verán una pasarela falsa: no se cobra nada.</p>}
      </fieldset>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={settings.isOpen} onChange={(e) => field('isOpen', e.target.checked)} />
        Tienda abierta al público
      </label>
      <button className="btn-primary self-start" disabled={!settings.storeName.trim()} onClick={() => void save()}>
        Guardar
      </button>
    </div>
  );
};
