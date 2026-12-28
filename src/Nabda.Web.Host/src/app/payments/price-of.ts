import { PlanDto } from '@shared/service-proxies/service-proxies';

/**
 * What the months cost, as the server counts it. A clinic that moves to a more expensive plan also pays the difference
 * for the time it already paid for.
 */
export function priceOf(
    plan: PlanDto | undefined,
    months: number | null,
    current?: PlanDto,
    monthsToTopUp = 0
): number | null {
    if (!plan || !months) {
        return null;
    }
    // In piastres, because 299.9 * 3 is not exactly 899.7 here
    const price = Math.round(plan.monthlyPrice * 100);
    const difference = current ? Math.max(0, price - Math.round(current.monthlyPrice * 100)) : 0;
    return (price * months + difference * monthsToTopUp) / 100;
}

/** Costs or allows less, so it waits until the paid time is nearly over. */
export function isLowerPlan(plan: PlanDto, current: PlanDto): boolean {
    return (
        plan.monthlyPrice < current.monthlyPrice ||
        plan.maxBranches < current.maxBranches ||
        plan.maxReceptionists < current.maxReceptionists
    );
}
