import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { invoicesApi } from '../api/invoices.api';
import { OnboardingStatus } from '../types';

export const OnboardingBanner: React.FC = () => {
  const [status, setStatus] = useState<OnboardingStatus | null>(null);

  useEffect(() => {
    // The banner is only a reminder, so a failed request just leaves it hidden.
    invoicesApi.getOnboarding().then(setStatus).catch(() => setStatus(null));
  }, []);

  if (!status || status.isComplete) return null;

  return (
    <div className="card p-4 mb-4 border-l-4 border-blue-500 flex flex-wrap items-center gap-4">
      <div className="flex-1 min-w-60">
        <p className="text-sm font-semibold">Completa el perfil de tu negocio</p>
        <p className="text-sm text-gray-500 mb-2">
          {status.completedCount} de {status.totalCount} pasos completados. Tus facturas usan estos datos.
        </p>
        <progress className="w-full h-2 accent-blue-600" value={status.completedCount} max={status.totalCount} />
      </div>
      <Link to="/onboarding" className="btn-primary">Continuar configuración</Link>
    </div>
  );
};
