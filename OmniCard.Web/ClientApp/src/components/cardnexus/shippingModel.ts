import type { QueryClient } from '@tanstack/react-query';
import { ApiError } from '../../api/client';
import type { CardNexusOrderSummaryDto, OrderDto } from '../../api/types';

export const CORRECTION_REASONS = ['typo', 'wrong_tracking_number', 'new_label_issued', 'combined_shipment', 'other'];
export const MAX_POSTPONE_DAYS = 90;
export const MAX_ORDERS = 100;

/** A tracking number the way CardNexus takes it: without spaces, 5 to 50 letters, digits, - or _. */
export const cleanTracking = (text: string) => text.replace(/\s/g, '');
export const isTracking = (text: string) => /^[A-Za-z0-9_-]{5,50}$/.test(cleanTracking(text));

/** `days` from now as a day CardNexus takes (its days are UTC). */
export const dayFromNow = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);

type CardNexusOrderRow = OrderDto & { cardNexus: CardNexusOrderSummaryDto };
const isOpen = (o: OrderDto): o is CardNexusOrderRow =>
  o.cardNexus?.status === 'pending_shipment' && (o.status === 'Created' || o.status === 'Packed') && !o.cardNexus.shipping;

/** Orders the store ships itself and can mark shipped together. */
export const bulkShippable = (orders: OrderDto[]) => orders.filter(isOpen).filter((o) => !o.cardNexus.shippingManagedByCardNexus);
/** Pre-orders whose ship date can still move. */
export const postponable = (orders: OrderDto[]) => orders.filter(isOpen).filter((o) => !!o.cardNexus.shipsOn);

/** After an order changed on CardNexus: everything that shows it. */
export function refreshCardNexusOrders(qc: QueryClient) {
  for (const key of ['cardnexus-order', 'order', 'orders', 'dashboard', 'notifications']) qc.invalidateQueries({ queryKey: [key] });
}

/** CardNexus's own code for a refusal, when there is one. */
export const refusalCode = (e: unknown) => (e instanceof ApiError ? (e.body as { code?: string } | undefined)?.code : undefined);
