import React, { useCallback, useEffect, useState } from 'react';
import { storeApi, storeErrorMessage } from '../../api/store.api';
import { LoadingSpinner } from '../../components/LoadingSpinner';
import type { StoreOrder } from '../../types/store';
import { eur } from './StorePlanPanel';

const statusLabel: Record<StoreOrder['status'], string> = {
  PendingPayment: 'Pendiente de pago',
  Confirmed: 'Confirmado',
  Fulfilled: 'Entregado',
  Cancelled: 'Cancelado',
  Expired: 'Caducado',
};

export const StoreOrdersPanel: React.FC = () => {
  const [orders, setOrders] = useState<StoreOrder[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setOrders(await storeApi.orders());
  }, []);

  useEffect(() => {
    load()
      .catch((e) => setError(storeErrorMessage(e, 'No se pudieron cargar los pedidos')))
      .finally(() => setLoading(false));
  }, [load]);

  const run = async (action: () => Promise<unknown>, failure: string) => {
    setError(null);
    try {
      await action();
      await load();
    } catch (e) {
      setError(storeErrorMessage(e, failure));
    }
  };

  if (loading) return <LoadingSpinner />;

  return (
    <div className="flex flex-col gap-3">
      {error && <p role="alert" className="text-sm text-red-600 bg-red-50 rounded p-2">{error}</p>}
      {orders.map((order) => (
        <div key={order.id} className="card text-sm flex flex-col gap-1">
          <div className="flex justify-between">
            <span className="font-semibold">#{order.number} · {order.customerName}</span>
            <span>{eur(order.totalAmount)} · {statusLabel[order.status]}</span>
          </div>
          <p className="text-xs text-gray-500">
            {order.customerEmail}{order.customerPhone ? ` · ${order.customerPhone}` : ''} ·{' '}
            {{ PayOnPickup: 'Pago en la recogida', BankTransfer: 'Transferencia', Card: 'Tarjeta online' }[order.paymentMethod]}
            {order.paidAt ? ` · pagado ${new Date(order.paidAt).toLocaleString('es-ES')}` : ''}
            {order.shopCustomerId ? ' · cliente registrado' : ''}
          </p>
          {order.paidAt && order.status !== 'Confirmed' && order.status !== 'Fulfilled' && (
            <p className="text-xs text-red-700 bg-red-50 rounded p-1.5">
              El cliente pagó online pero el pedido no está confirmado (sin stock o cancelado): devuelve el importe desde tu TPV.
            </p>
          )}
          {order.shippingAddress && <p className="text-xs"><span className="font-medium">Envío:</span> {order.shippingAddress}</p>}
          {order.billingTaxId && (
            <p className="text-xs">
              <span className="font-medium">Factura:</span> {order.billingName} · {order.billingTaxId}
              {order.billingAddress ? ` · ${order.billingAddress}` : ''}
            </p>
          )}
          <ul className="text-xs">
            {order.lines.map((line, index) => (
              <li key={index}>{line.quantity} × {line.productName}</li>
            ))}
          </ul>
          <div className="flex gap-3 mt-1">
            {(order.status === 'PendingPayment' || order.status === 'Expired') && (
              <button className="text-blue-600" onClick={() => void run(() => storeApi.confirmPayment(order.id), 'No se pudo confirmar el pago')}>
                Confirmar pago
              </button>
            )}
            {order.status === 'Confirmed' && (
              <button className="text-blue-600" onClick={() => void run(() => storeApi.fulfill(order.id), 'No se pudo marcar como entregado')}>
                Marcar entregado
              </button>
            )}
            {(order.status === 'PendingPayment' || order.status === 'Confirmed') && (
              <button
                className="text-red-600"
                onClick={() => {
                  if (window.confirm('¿Cancelar el pedido? El stock volverá al almacén.')) void run(() => storeApi.cancelOrder(order.id), 'No se pudo cancelar el pedido');
                }}
              >
                Cancelar
              </button>
            )}
          </div>
        </div>
      ))}
      {orders.length === 0 && <p className="text-sm text-gray-500">Todavía no hay pedidos.</p>}
    </div>
  );
};
