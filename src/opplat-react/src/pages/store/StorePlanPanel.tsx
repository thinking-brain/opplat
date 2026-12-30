import React, { useState } from 'react';
import { storeApi, storeErrorMessage } from '../../api/store.api';
import type { OnlineStoreOverview, StoreTrafficPlan } from '../../types/store';

export const eur = (value: number) => new Intl.NumberFormat('es-ES', { style: 'currency', currency: 'EUR' }).format(value);

const limitText = (plan: StoreTrafficPlan) =>
  `${plan.maxMonthlyPageViews.toLocaleString('es-ES')} visitas · ${plan.maxMonthlyOrders > 0 ? `${plan.maxMonthlyOrders} pedidos` : 'pedidos ilimitados'} · ${plan.maxImageStorageGb} GB de imágenes`;

const overageText = (plan: StoreTrafficPlan) =>
  plan.hardCap
    ? 'Al llegar al límite la tienda se pausa hasta el siguiente ciclo (sin coste extra).'
    : `Exceso: ${eur(plan.overageBlockPrice)} por cada ${plan.overageBlockViews.toLocaleString('es-ES')} visitas adicionales (máximo 3× la cuota del plan).`;

interface Props {
  overview: OnlineStoreOverview;
  onChange: (overview: OnlineStoreOverview) => void;
}

export const StorePlanPanel: React.FC<Props> = ({ overview, onChange }) => {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [planCode, setPlanCode] = useState(overview.currentPlan?.code ?? 'free');
  const [subdomain, setSubdomain] = useState('');

  const run = async (action: () => Promise<OnlineStoreOverview>, failure: string) => {
    setBusy(true);
    setError(null);
    try {
      onChange(await action());
    } catch (e) {
      setError(storeErrorMessage(e, failure));
    } finally {
      setBusy(false);
    }
  };

  const selected = overview.availablePlans.find((p) => p.code === planCode);
  const active = overview.enabled;

  return (
    <div className="flex flex-col gap-4">
      {error && <p role="alert" className="text-sm text-red-600 bg-red-50 rounded p-2">{error}</p>}

      {overview.status === 'Suspended' && (
        <div className="rounded border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900">
          La tienda está suspendida por un pago fallido. Pendiente: {eur(overview.pendingCharges)}.
          <button className="btn-primary ml-3" disabled={busy} onClick={() => void run(storeApi.reactivate, 'No se pudo reactivar la tienda')}>
            Pagar y reactivar
          </button>
        </div>
      )}

      <div className="grid gap-3 md:grid-cols-2">
        {overview.availablePlans.map((plan) => {
          const isCurrent = active && overview.currentPlan?.code === plan.code;
          return (
            <label
              key={plan.code}
              className={`card cursor-pointer border-2 ${planCode === plan.code ? 'border-blue-500' : 'border-transparent'}`}
            >
              <input type="radio" className="mr-2" name="traffic-plan" checked={planCode === plan.code} onChange={() => setPlanCode(plan.code)} />
              <span className="font-semibold">{plan.name}</span>
              <span className="float-right font-semibold">{plan.monthlyPrice === 0 ? 'Gratis' : `${eur(plan.monthlyPrice)}/mes`}</span>
              <p className="text-xs text-gray-500 mt-1">{limitText(plan)}</p>
              <p className="text-xs text-gray-500">{overageText(plan)}</p>
              {plan.showPoweredByBadge && <p className="text-xs text-gray-500">Incluye distintivo «Powered by Opplat».</p>}
              {isCurrent && <p className="text-xs text-green-700 mt-1">Plan actual</p>}
              {overview.pendingPlan?.code === plan.code && <p className="text-xs text-amber-700 mt-1">Se aplicará en el próximo ciclo</p>}
            </label>
          );
        })}
      </div>

      {!active && (
        <div className="card flex flex-col gap-2">
          <h3 className="font-semibold">Dirección de la tienda</h3>
          <div className="flex items-center gap-2">
            <input
              className="input-field"
              placeholder="mi-tienda"
              value={subdomain}
              onChange={(e) => setSubdomain(e.target.value.toLowerCase())}
            />
            <span className="text-sm text-gray-500 whitespace-nowrap">.{overview.pricing.subdomainRoot}</span>
          </div>
          <p className="text-xs text-gray-500">
            Más adelante podrás usar tu propio dominio ({eur(overview.pricing.customDomainMonthlyFee)}/mes) o contratar uno con nosotros.
            {selected && selected.monthlyPrice > 0 && ` Se cobrará ${eur(selected.monthlyPrice)} ahora con tu tarjeta guardada.`}
          </p>
          <button
            className="btn-primary self-start"
            disabled={busy || !subdomain || !selected}
            onClick={() => void run(() => storeApi.enable(planCode, subdomain), 'No se pudo activar la tienda')}
          >
            Activar tienda online
          </button>
        </div>
      )}

      {active && overview.status === 'Active' && (
        <div className="card flex flex-col gap-2">
          <p className="text-sm">
            Cuota mensual estimada: <strong>{eur(overview.estimatedMonthlyTotal)}</strong> (sin IVA). Próximo cargo:{' '}
            {overview.nextChargeDate ? new Date(overview.nextChargeDate).toLocaleDateString('es-ES') : '—'}.
          </p>
          {overview.usage && (
            <p className="text-xs text-gray-500">
              Este ciclo: {overview.usage.pageViews.toLocaleString('es-ES')} / {overview.usage.pageViewLimit.toLocaleString('es-ES')} visitas ·{' '}
              {overview.usage.orders} pedidos{overview.usage.orderLimit > 0 ? ` / ${overview.usage.orderLimit}` : ''}
            </p>
          )}
          <div className="flex gap-2">
            <button
              className="btn-primary"
              disabled={busy || planCode === overview.currentPlan?.code}
              onClick={() => void run(() => storeApi.changePlan(planCode), 'No se pudo cambiar el plan')}
            >
              Cambiar plan
            </button>
            {overview.cancelAtCycleEnd ? (
              <button className="text-sm text-blue-600" disabled={busy} onClick={() => void run(storeApi.reactivate, 'No se pudo reactivar')}>
                Mantener la tienda
              </button>
            ) : (
              <button
                className="text-sm text-red-600"
                disabled={busy}
                onClick={() => {
                  if (window.confirm('¿Cancelar la tienda al final del ciclo actual?')) void run(storeApi.cancel, 'No se pudo cancelar');
                }}
              >
                Cancelar tienda
              </button>
            )}
          </div>
          <p className="text-xs text-gray-500">
            Las mejoras de plan se cobran de inmediato (prorrateado); las bajadas se aplican al final del ciclo.
          </p>
        </div>
      )}
    </div>
  );
};
