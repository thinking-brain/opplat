import axios from 'axios';
import { CompanyType, IrpfMethod, TaxPeriodicity, VatRegime } from '../types';

export const COMPANY_TYPES: { value: CompanyType; label: string }[] = [
  { value: 'Autonomo', label: 'Autónomo (persona física)' },
  { value: 'SociedadLimitada', label: 'Sociedad limitada (SL)' },
];

export const VAT_REGIMES: { value: VatRegime; label: string }[] = [
  { value: 'General', label: 'Régimen general' },
  { value: 'Simplified', label: 'Régimen simplificado' },
  { value: 'RecargoEquivalencia', label: 'Recargo de equivalencia' },
  { value: 'Exempt', label: 'Actividad exenta de IVA' },
];

export const IRPF_METHODS: { value: IrpfMethod; label: string }[] = [
  { value: 'Direct', label: 'Estimación directa' },
  { value: 'Objective', label: 'Estimación objetiva (módulos)' },
];

export const TAX_PERIODICITIES: { value: TaxPeriodicity; label: string }[] = [
  { value: 'Quarterly', label: 'Trimestral' },
  { value: 'Monthly', label: 'Mensual' },
];

export const apiErrorMessage = (error: unknown, fallback: string): string =>
  (axios.isAxiosError<{ message?: string }>(error) && error.response?.data?.message) || fallback;
