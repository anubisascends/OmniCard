import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api/client';
import type {
  CounterCartDto,
  CounterCartUpdateRequest,
  CounterCompleteResultDto,
  CounterDraftDto,
  CounterLineUpdateRequest,
} from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { useManagerApproval } from '../staff/ManagerApproval';

/** The cart this browser is working on, per site (a per-browser convenience: carts themselves are on the server).
 * Counter and Register share it, so a sale started on one carries on on the other. */
const cartKey = (siteId: number) => `omnicard.counter.cart.${siteId}`;
const WALK_IN_KEY = 'omnicard.counter.walkIn';

function readNumber(key: string): number | null {
  try {
    const v = Number(localStorage.getItem(key));
    return Number.isInteger(v) && v > 0 ? v : null;
  } catch {
    return null;
  }
}
function writeNumber(key: string, value: number | null) {
  try {
    if (value == null) localStorage.removeItem(key);
    else localStorage.setItem(key, String(value));
  } catch {
    // Per-browser convenience only.
  }
}

/**
 * The sale in progress at the counter's site, shared by Sales ▸ Counter and the touch Register: which cart this
 * browser is on, the parked carts, and every change (each answered by the server with the recalculated cart).
 * A cart is made when the first thing goes in, so empty carts don't pile up.
 */
export function useCounterSale() {
  const qc = useQueryClient();
  const withApproval = useManagerApproval();
  const { siteId, sites, multiSite } = useSite();
  const site = siteId ?? (multiSite ? undefined : sites.find((s) => s.isDefault)?.id);
  const siteName = multiSite ? sites.find((s) => s.id === site)?.name : undefined;
  const canWriteSite = site !== undefined && (!multiSite || sites.find((s) => s.id === site)?.access === 'Write');

  const [cartId, setCartIdState] = useState<number | null>(null);
  const [walkInId, setWalkInId] = useState<number | null>(() => readNumber(WALK_IN_KEY));
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<CounterCompleteResultDto | null>(null);

  const setCartId = (id: number | null) => {
    setCartIdState(id);
    if (site !== undefined) writeNumber(cartKey(site), id);
  };
  // Pick up this browser's cart for the site (after a reload, or switching sites).
  useEffect(() => {
    setCartIdState(site !== undefined ? readNumber(cartKey(site)) : null);
  }, [site]);

  const cart = useQuery({
    queryKey: ['counter-cart', cartId],
    queryFn: () => api.counterCart(cartId!),
    enabled: cartId != null,
    retry: false,
  });
  // A cart that was sold, thrown away or purged elsewhere: start afresh.
  useEffect(() => {
    if (cart.error instanceof ApiError && (cart.error.status === 404 || cart.error.status === 409)) setCartId(null);
    else if (cart.data?.completedAt) setCartId(null);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cart.error, cart.data?.completedAt]);
  useEffect(() => {
    if (cart.data?.walkIn && cart.data.customerId !== walkInId) {
      setWalkInId(cart.data.customerId);
      writeNumber(WALK_IN_KEY, cart.data.customerId);
    }
  }, [cart.data, walkInId]);

  const drafts = useQuery({
    queryKey: ['counter-carts', site ?? null],
    queryFn: () => api.counterCarts(site),
    enabled: site !== undefined,
    refetchInterval: 30_000,
  });
  const parked = (drafts.data ?? []).filter((d) => d.id !== cartId);

  const show = (c: CounterCartDto) => {
    qc.setQueryData(['counter-cart', c.id], c);
    void qc.invalidateQueries({ queryKey: ['counter-carts'] });
  };

  /** Runs a cart change; the server answers with the whole recalculated cart. */
  const change = useMutation({
    mutationFn: (fn: () => Promise<CounterCartDto | void>) => withApproval(fn),
    onMutate: () => setError(null),
    onSuccess: (c) => {
      if (c) show(c);
      // Every change can move the parked list (a discarded or emptied cart leaves it).
      void qc.invalidateQueries({ queryKey: ['counter-carts'] });
    },
    onError: (e) => {
      setError((e as Error).message);
      if (cartId != null) void qc.invalidateQueries({ queryKey: ['counter-cart', cartId] });
    },
  });

  /** The cart to add to, made when the first thing goes in. */
  const ensureCart = async (): Promise<number> => {
    if (cartId != null) return cartId;
    const created = await api.counterCartCreate(site);
    show(created);
    setCartId(created.id);
    return created.id;
  };

  /** Puts copies of a lot in the sale; resolves with the cart (rejects when the server refused). */
  const addLot = async (lotId: number, quantity = 1) => {
    const c = await change.mutateAsync(async () => api.counterAdd(await ensureCart(), lotId, quantity));
    void qc.invalidateQueries({ queryKey: ['counter-stock'] });
    return c as CounterCartDto;
  };
  const onLine = (lineId: number, body: CounterLineUpdateRequest) =>
    change.mutate(() => api.counterLineUpdate(cartId!, lineId, body));
  const onRemove = (lineId: number) => change.mutate(() => api.counterLineRemove(cartId!, lineId));
  const onCart = (body: CounterCartUpdateRequest) => change.mutate(() => api.counterCartUpdate(cartId!, body));
  /** Uses reward points on the sale (0 takes them off). */
  const onPoints = (body: { points: number } | { credit: number }) => change.mutate(() => api.counterPoints(cartId!, body));
  const onCustomer = (customerId: number | null) =>
    change.mutate(async () => api.counterCustomer(await ensureCart(), customerId));

  /** Takes a cart off the parked list at once (the server has already thrown it away). */
  const forgetCart = (id: number) => {
    qc.removeQueries({ queryKey: ['counter-cart', id] });
    qc.setQueryData<CounterDraftDto[]>(['counter-carts', site ?? null], (old) => old?.filter((d) => d.id !== id));
  };

  /** Leaving a sale with nothing in it throws it away instead of parking an empty cart. */
  const leaveCart = () => {
    const leaving = cartId != null ? qc.getQueryData<CounterCartDto>(['counter-cart', cartId]) : undefined;
    if (leaving && leaving.lines.length === 0 && !leaving.completedAt) {
      forgetCart(leaving.id);
      void api
        .counterCartDiscard(leaving.id)
        .catch(() => undefined)
        .finally(() => void qc.invalidateQueries({ queryKey: ['counter-carts'] }));
    }
  };

  /** Parks the sale in progress (or drops it when empty) and starts afresh. */
  const newSale = () => {
    leaveCart();
    setCartId(null);
    setDone(null);
    setError(null);
  };

  /** Throws the sale away (after the caller confirmed); its copies go back on sale. */
  const discard = (after?: () => void) => {
    if (cartId == null) return;
    const id = cartId;
    change.mutate(async () => {
      await api.counterCartDiscard(id);
      // Off the screen before its query goes, or the still-mounted query fetches the deleted cart again.
      setCartId(null);
      forgetCart(id);
      setDone(null);
      after?.();
    });
  };

  /** Picks a parked sale up again. */
  const resume = (id: number) => {
    setDone(null);
    setError(null);
    leaveCart();
    setCartId(id);
  };

  /** Everything a completed sale changes. */
  const afterSale = () => {
    void qc.invalidateQueries({ queryKey: ['counter-carts'] });
    void qc.invalidateQueries({ queryKey: ['counter-stock'] });
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['customer-rewards'] });
    void qc.invalidateQueries({ queryKey: ['orders'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
    void qc.invalidateQueries({ queryKey: ['register-shift'] });
  };

  const onPaid = (result: CounterCompleteResultDto) => {
    setDone(result);
    const paid = cartId;
    setCartId(null);
    if (paid != null) qc.removeQueries({ queryKey: ['counter-cart', paid] });
    afterSale();
  };

  return {
    site,
    siteName,
    multiSite,
    canWriteSite,
    cartId,
    setCartId,
    cart,
    current: cartId != null ? cart.data : undefined,
    walkInId,
    parked,
    error,
    setError,
    done,
    setDone,
    change,
    busy: change.isPending,
    withApproval,
    ensureCart,
    addLot,
    onLine,
    onRemove,
    onCart,
    onCustomer,
    onPoints,
    leaveCart,
    newSale,
    discard,
    resume,
    onPaid,
    afterSale,
  };
}

export type CounterSale = ReturnType<typeof useCounterSale>;
