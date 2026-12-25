import { createContext, useContext } from 'react';
import type { KioskCustomerAccountDto } from '../api/types';

/** A card to ask for: one on show here (`key`), or one from the catalog. The rest is only for showing it. */
export interface WantedCard {
  key?: string;
  game?: string;
  cardId?: string;
  name: string;
  setCode?: string | null;
  setName?: string | null;
  number?: string | null;
  imageUri?: string | null;
  isFoil?: boolean;
}

export type AccountTab = 'account' | 'buyList';

export interface KioskAccount {
  /** Customers can sign in on this kiosk. */
  enabled: boolean;
  signedIn: boolean;
  /** The signed-in customer, once loaded. */
  account: KioskCustomerAccountDto | null;
  /** New customers can make their own account here. */
  canSignUp: boolean;
  openSignIn: () => void;
  openSignUp: () => void;
  openAccount: (tab?: AccountTab) => void;
  /** Ask what the customer wants of a card and put it on their buy list, signing in first if need be. */
  want: (card: WantedCard) => void;
  signOut: () => void;
  /** The server signed them out already (new pick list, list sent): clear what this screen knows of them. */
  forget: () => void;
}

export const KioskAccountContext = createContext<KioskAccount | null>(null);

export function useKioskAccount(): KioskAccount {
  const value = useContext(KioskAccountContext);
  if (!value) throw new Error('useKioskAccount needs a KioskAccountProvider');
  return value;
}

/** Everything the kiosk knows of the signed-in customer is cached under this key, so signing out can drop it all. */
export const ACCOUNT_KEY = 'kiosk-account';
