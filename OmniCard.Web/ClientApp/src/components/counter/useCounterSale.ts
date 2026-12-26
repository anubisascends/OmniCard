import { useEffect, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api/client';
import type {
  CounterCartDto,
  CounterCartUpdateRequest,
  CounterCompleteResultDto,
  CounterDraftDto,
  CounterLineUpdateRequest,
  CounterPartialPaymentRequest,
  CounterPaymentRequest,
  PaymentTender,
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
 *
 * A parked ticket can be a customer's tab: payments (`addPayment`) stay on it while it's put aside (`park`) and picked up
 * again, and `complete` takes only the rest.
 *
 * Changes run one after another: each is made to the ticket as the one before left it, and the server refuses one made
 * from an older copy (another register changed the ticket), which loads it afresh.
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
  /** The ticket that was just put aside, to say so. */
  const [putBy, setPutBy] = useState<CounterCartDto | null>(null);

  // The cart as queued changes see it: a render may be behind them.
  const cartIdRef = useRef<number | null>(null);
  const setCartId = (id: number | null) => {
    cartIdRef.current = id;
    setCartIdState(id);
    if (site !== undefined) writeNumber(cartKey(site), id);
  };
  // Pick up this browser's cart for the site (after a reload, or switching sites).
  useEffect(() => {
    const id = site !== undefined ? readNumber(cartKey(site)) : null;
    cartIdRef.current = id;
    setCartIdState(id);
    setPutBy(null);
  }, [site]);

  const cart = useQuery({
    queryKey: ['counter-cart', cartId],
    queryFn: async () => {
      const fresh = await api.counterCart(cartId!);
      // A change made meanwhile has already answered with a newer copy.
      const shown = qc.getQueryData<CounterCartDto>(['counter-cart', cartId]);
      return shown && shown.revision > fresh.revision ? shown : fresh;
    },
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
    scope: { id: 'counter-cart' },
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

  /** The same, for a dialog that shows its own error and works on while it's open (`run` gives the result back). */
  const quiet = useMutation<unknown, Error, () => Promise<unknown>>({
    scope: { id: 'counter-cart' },
    mutationFn: (fn) => withApproval(fn),
    onError: () => {
      if (cartId != null) void qc.invalidateQueries({ queryKey: ['counter-cart', cartId] });
    },
  });
  const run = <T,>(fn: () => Promise<T>) => quiet.mutateAsync(fn) as Promise<T>;

  /** The cart to add to, made when the first thing goes in. */
  const ensureCart = async (): Promise<number> => {
    if (cartIdRef.current != null) return cartIdRef.current;
    setPutBy(null);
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

  /**
   * Puts the ticket in progress aside, inside a queued change: an empty one is thrown away, anything else is parked with
   * its payments. The server refuses to park a ticket that was paid too much; it then stays on screen with the reason.
   * Resolves with the parked ticket.
   */
  const putAside = async (): Promise<CounterCartDto | null> => {
    const id = cartIdRef.current;
    if (id == null) return null;
    const leaving = qc.getQueryData<CounterCartDto>(['counter-cart', id]);
    let parkedCart: CounterCartDto | null = null;
    try {
      if (leaving && leaving.lines.length === 0 && leaving.paid === 0) await api.counterCartDiscard(id);
      else parkedCart = await api.counterPark(id);
    } catch (e) {
      // Already gone (sold or thrown away elsewhere): nothing to put aside.
      if (!(e instanceof ApiError && e.status === 404)) throw e;
    }
    // Off the screen before its query goes, or the still-mounted query fetches it again.
    setCartId(null);
    if (parkedCart) qc.removeQueries({ queryKey: ['counter-cart', id] });
    else forgetCart(id);
    return parkedCart;
  };

  /** Parks the sale in progress (or drops it when empty) and starts afresh. */
  const newSale = (after?: () => void) =>
    change.mutate(async () => {
      const parkedCart = await putAside();
      setPutBy(parkedCart);
      setDone(null);
      after?.();
    });

  /** Throws the sale away (after the caller confirmed); its copies go back on sale. With payments on it every one goes
   * back the way it was made, which needs `voidPayments`. Rejects when the server refused. */
  const discard = async (options?: { voidPayments: boolean; reason?: string | null }) => {
    if (cartId == null) return;
    const id = cartId;
    await run(() => api.counterCartDiscard(id, options));
    setCartId(null);
    forgetCart(id);
    setDone(null);
    setError(null);
    if (options?.voidPayments) afterMoney();
    void qc.invalidateQueries({ queryKey: ['counter-carts'] });
    void qc.invalidateQueries({ queryKey: ['counter-stock'] });
  };

  /** Picks a parked sale up again (what's on screen is put aside first). */
  const resume = (id: number) =>
    change.mutate(async () => {
      await putAside();
      setPutBy(null);
      setDone(null);
      setCartId(id);
    });

  /** Names the ticket (its box saves on leaving it, which mustn't swallow the tap that left it: never `busy`). */
  const setNote = (note: string) => {
    const id = cartId!;
    void run(() => api.counterCartUpdate(id, { note }))
      .then(show)
      .catch((e: Error) => setError(e.message));
  };

  /** What taking or giving back money changes besides the ticket. */
  const afterMoney = () => {
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['customer-credit'] });
    void qc.invalidateQueries({ queryKey: ['customer-rewards'] });
    void qc.invalidateQueries({ queryKey: ['register-shift'] });
  };
  /** Pays part of what's due: the ticket stays open. Rejects when the server refused. */
  const addPayment = async (body: CounterPartialPaymentRequest) => {
    const id = cartId!;
    const result = await run(() => api.counterPayment(id, body));
    show(result.cart);
    afterMoney();
    return result;
  };
  const voidPayment = async (paymentId: number, reason: string | null) => {
    const id = cartId!;
    show(await run(() => api.counterPaymentVoid(id, paymentId, reason)));
    afterMoney();
  };
  /** Gives back what was paid beyond the total. */
  const refundExcess = async (tender: PaymentTender, reference: string | null) => {
    const id = cartId!;
    show(await run(() => api.counterRefundExcess(id, tender, reference)));
    afterMoney();
  };

  /** Everything a completed sale changes. */
  const afterSale = () => {
    void qc.invalidateQueries({ queryKey: ['counter-carts'] });
    void qc.invalidateQueries({ queryKey: ['counter-stock'] });
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['customer-credit'] });
    void qc.invalidateQueries({ queryKey: ['customer-rewards'] });
    void qc.invalidateQueries({ queryKey: ['orders'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
    void qc.invalidateQueries({ queryKey: ['register-shift'] });
  };

  const current = cartId != null ? cart.data : undefined;

  /** Finishes the sale: `payments` cover what's still due after earlier payments and reward points. Rejects when the
   * server refused. */
  const complete = async (payments: CounterPaymentRequest[]) => {
    if (!current) return;
    const { id, total, paid, rewards } = current;
    const result = await run(() =>
      api.counterComplete(id, { expectedTotal: total, paidBefore: paid, pointsCredit: rewards?.redeemCredit ?? 0, payments }),
    );
    setDone(result);
    setError(null);
    setCartId(null);
    qc.removeQueries({ queryKey: ['counter-cart', id] });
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
    current,
    walkInId,
    parked,
    error,
    setError,
    done,
    setDone,
    putBy,
    setPutBy,
    change,
    busy: change.isPending,
    ensureCart,
    addLot,
    onLine,
    onRemove,
    onCart,
    onCustomer,
    onPoints,
    putAside,
    newSale,
    discard,
    resume,
    setNote,
    addPayment,
    voidPayment,
    refundExcess,
    complete,
    afterSale,
  };
}

export type CounterSale = ReturnType<typeof useCounterSale>;
