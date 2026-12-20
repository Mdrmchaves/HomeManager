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

export type StockExit = 'consume' | 'discard';

export interface RemoveStockRequest {
  quantity: number;
  unit: QuantityUnit;
  productId: string;
  force?: boolean;
}

/** Only the fields the web reads. */
export interface StockOperationResponse {
  operationId: string;
  product: PantryProduct;
}

/** Body of the pantry's 400, 404 and 409. */
export interface PantryError {
  code: string;
  message: string;
}
