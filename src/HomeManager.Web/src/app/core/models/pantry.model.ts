/** Subset of src/HomeManager.Contracts/Pantry that the web reads. */
export type ContentUnit = 'g' | 'ml' | 'un';
export type QuantityUnit = 'package' | 'g' | 'kg' | 'ml' | 'l' | 'un';

export interface ToMinimum {
  packages: number | null;
  packageContent: number | null;
  missingContent: number | null;
}

export interface PantryProduct {
  id: string;
  name: string;
  contentUnit: ContentUnit;
  totalPackages: number;
  totalContent: number;
  /** True when totalContent is partial because some lot has no known package size. */
  hasUnknownContent: boolean;
  minQuantity: number | null;
  minUnit: QuantityUnit | null;
  level: 'ok' | 'low' | 'out';
  expiry: 'none' | 'ok' | 'expiringSoon' | 'expired';
  nextExpiresOn: string | null;
  toMinimum: ToMinimum | null;
  categoryName: string | null;
}

export interface ShoppingItem {
  id: string;
  productId: string | null;
  name: string;
  requestedQuantity: number | null;
  requestedUnit: QuantityUnit | null;
  toMinimum: ToMinimum | null;
  contentUnit: ContentUnit | null;
  note: string | null;
  source: 'manual' | 'agent';
  createdAt: string;
}

export interface ShoppingList {
  items: ShoppingItem[];
  suggestions: PantryProduct[];
}
