import { PlanDto } from '@shared/service-proxies/service-proxies';

/** In piastres first, because 299.9 * 3 is not exactly 899.7 here. */
export function priceOf(plan: PlanDto | undefined, months: number | null): number | null {
    return plan && months ? (Math.round(plan.monthlyPrice * 100) * months) / 100 : null;
}
