import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Check } from 'lucide-react';
import { invoicesApi } from '../api/invoices.api';
import { LoadingSpinner } from '../components/LoadingSpinner';
import { LogoUploader } from '../components/LogoUploader';
import { OnboardingStatus, OnboardingStepKey, TenantFiscalSettings } from '../types';
import {
  apiErrorMessage,
  COMPANY_TYPES,
  IRPF_METHODS,
  TAX_PERIODICITIES,
  VAT_REGIMES,
} from '../utils/businessProfile';

const STEP_TITLES: Record<OnboardingStepKey, string> = {
  'legal-type': 'Forma jurídica',
  'tax-id': 'Nombre y NIF',
  address: 'Domicilio fiscal',
  vat: 'Régimen de IVA',
  irpf: 'Método de IRPF',
  series: 'Serie de facturación',
  logo: 'Logo',
  bank: 'Cuenta bancaria',
};

const empty: TenantFiscalSettings = {
  legalName: '',
  taxId: '',
  fiscalAddress: '',
  country: 'ES',
  defaultSeries: 'A',
  invoicingMode: 'None',
  simplifiedInvoiceThreshold: 400,
  vatRegime: 'General',
  taxPeriodicity: 'Quarterly',
};

export const OnboardingPage: React.FC = () => {
  const [status, setStatus] = useState<OnboardingStatus | null>(null);
  const [form, setForm] = useState<TenantFiscalSettings>(empty);
  const [activeStep, setActiveStep] = useState<OnboardingStepKey | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    (async () => {
      try {
        const [progress, settings] = await Promise.all([invoicesApi.getOnboarding(), invoicesApi.getSettings()]);
        setForm({
          ...empty,
          ...settings,
          country: settings.country || empty.country,
          defaultSeries: settings.defaultSeries || empty.defaultSeries,
        });
        setActiveStep(progress.currentStep);
        setStatus(progress);
      } catch (err) {
        setError(apiErrorMessage(err, 'No se pudo cargar la configuración inicial'));
      }
    })();
  }, []);

  const goTo = (step: OnboardingStepKey | null) => {
    setError('');
    setActiveStep(step);
  };

  const change = (changes: Partial<TenantFiscalSettings>) => setForm(f => ({ ...f, ...changes }));

  const save = async (step: OnboardingStepKey, data: TenantFiscalSettings) => {
    setSaving(true);
    setError('');
    try {
      const progress = await invoicesApi.completeOnboardingStep(step, data);
      setStatus(progress);
      const next = progress.steps[progress.steps.findIndex(s => s.key === step) + 1]?.key;
      setActiveStep(progress.isComplete ? null : next ?? progress.currentStep);
    } catch (err) {
      setError(apiErrorMessage(err, 'No se pudo guardar este paso'));
    } finally {
      setSaving(false);
    }
  };

  if (!status) {
    return error ? <p className="text-sm text-red-700">{error}</p> : <LoadingSpinner />;
  }

  const index = status.steps.findIndex(s => s.key === activeStep);
  const step = status.steps[index];

  return (
    <div className="max-w-2xl">
      <h1 className="text-2xl font-bold mb-1">Configura tu negocio</h1>
      <p className="text-sm text-gray-500 mb-3">
        {status.completedCount} de {status.totalCount} pasos completados. Puedes salir y continuar más tarde.
      </p>
      <progress className="w-full h-2 mb-4 accent-blue-600" value={status.completedCount} max={status.totalCount} />

      <ol className="flex flex-wrap gap-2 mb-4">
        {status.steps.map(item => (
          <li key={item.key}>
            <button
              type="button"
              onClick={() => goTo(item.key)}
              aria-current={item.key === activeStep ? 'step' : undefined}
              className={`inline-flex items-center gap-1 px-3 py-1 rounded-full text-xs border ${item.key === activeStep ? 'border-blue-500 bg-blue-50 text-blue-700' : 'border-gray-200 text-gray-600 hover:border-gray-300'}`}
            >
              {item.completed && <Check size={12} aria-label="completado" />}
              {STEP_TITLES[item.key]}
            </button>
          </li>
        ))}
      </ol>

      {!step ? (
        <div className="card p-4 space-y-3">
          <h2 className="font-semibold text-gray-700">Tu perfil de negocio está completo</h2>
          <p className="text-sm text-gray-500">Estos datos se usan en tus facturas y PDFs.</p>
          <div className="flex gap-4 text-sm">
            <Link to="/" className="text-blue-600 hover:underline">Ir al inicio</Link>
            <Link to="/invoicing/settings" className="text-blue-600 hover:underline">Revisar los datos</Link>
          </div>
        </div>
      ) : (
        <form
          key={step.key}
          onSubmit={e => { e.preventDefault(); void save(step.key, form); }}
          className="card p-4 space-y-4"
        >
          <h2 className="font-semibold text-gray-700">{STEP_TITLES[step.key]}</h2>
          {error && <p className="text-sm text-red-700">{error}</p>}
          <StepFields step={step.key} form={form} change={change} />

          <div className="flex gap-2">
            {index > 0 && (
              <button type="button" className="btn-secondary" onClick={() => goTo(status.steps[index - 1].key)}>
                Atrás
              </button>
            )}
            {step.optional && (
              <button
                type="button"
                className="btn-secondary"
                disabled={saving}
                onClick={() => void save(step.key, { ...form, iban: null })}
              >
                Omitir
              </button>
            )}
            <button type="submit" className="btn-primary ml-auto" disabled={saving}>
              {saving ? 'Guardando...' : 'Guardar y continuar'}
            </button>
          </div>
        </form>
      )}
    </div>
  );
};

interface StepFieldsProps {
  step: OnboardingStepKey;
  form: TenantFiscalSettings;
  change: (changes: Partial<TenantFiscalSettings>) => void;
}

const StepFields: React.FC<StepFieldsProps> = ({ step, form, change }) => {
  switch (step) {
    case 'legal-type':
      return <Choices name="companyType" options={COMPANY_TYPES} value={form.companyType} onChange={companyType => change({ companyType })} />;
    case 'tax-id':
      return (
        <>
          <Field label="Razón social o nombre completo *" required value={form.legalName} onChange={legalName => change({ legalName })} />
          <Field label="NIF / CIF *" required value={form.taxId} onChange={taxId => change({ taxId })} />
        </>
      );
    case 'address':
      return (
        <>
          <Field label="Domicilio fiscal *" required value={form.fiscalAddress} onChange={fiscalAddress => change({ fiscalAddress })} />
          <Field label="País" value={form.country ?? ''} onChange={country => change({ country })} />
        </>
      );
    case 'vat':
      return (
        <>
          <Choices name="vatRegime" options={VAT_REGIMES} value={form.vatRegime} onChange={vatRegime => change({ vatRegime })} />
          <p className="text-sm font-medium text-gray-700">Periodicidad de las declaraciones</p>
          <Choices name="taxPeriodicity" options={TAX_PERIODICITIES} value={form.taxPeriodicity} onChange={taxPeriodicity => change({ taxPeriodicity })} />
        </>
      );
    case 'irpf':
      return <Choices name="irpfMethod" options={IRPF_METHODS} value={form.irpfMethod} onChange={irpfMethod => change({ irpfMethod })} />;
    case 'series':
      return (
        <Field
          label="Serie por defecto *"
          required
          maxLength={10}
          value={form.defaultSeries}
          onChange={value => change({ defaultSeries: value.toUpperCase() })}
        />
      );
    case 'logo':
      return <LogoUploader />;
    case 'bank':
      return <Field label="IBAN (aparecerá en tus facturas)" value={form.iban ?? ''} onChange={iban => change({ iban })} />;
  }
};

interface FieldProps {
  label: string;
  value: string;
  onChange: (value: string) => void;
  required?: boolean;
  maxLength?: number;
}

const Field: React.FC<FieldProps> = ({ label, value, onChange, required, maxLength }) => (
  <label className="block text-sm font-medium text-gray-700">
    {label}
    <input
      className="input-field mt-1"
      required={required}
      maxLength={maxLength}
      value={value}
      onChange={e => onChange(e.target.value)}
    />
  </label>
);

interface ChoicesProps<T extends string> {
  name: string;
  options: { value: T; label: string }[];
  value: T | null | undefined;
  onChange: (value: T) => void;
}

const Choices = <T extends string>({ name, options, value, onChange }: ChoicesProps<T>) => (
  <div className="space-y-2">
    {options.map(option => (
      <label
        key={option.value}
        className={`flex items-center gap-3 p-3 rounded-lg border cursor-pointer text-sm ${value === option.value ? 'border-blue-400 bg-blue-50' : 'border-gray-200 hover:border-gray-300'}`}
      >
        <input type="radio" name={name} required checked={value === option.value} onChange={() => onChange(option.value)} />
        {option.label}
      </label>
    ))}
  </div>
);
