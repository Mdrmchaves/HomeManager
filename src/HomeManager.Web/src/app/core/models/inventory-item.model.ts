export interface CategoryRef {
  id: string;
  name: string;
  type: string;
}

export interface LocationRef {
  id: string;
  name: string;
  icon?: string;
}

export interface InventoryItem {
  id: string;
  householdId: string;
  name: string;
  description?: string;
  value?: number;
  photoUrl?: string;
  location?: string;
  locationId?: string;
  locationRef?: LocationRef;
  category?: CategoryRef;
  categoryId?: string;
  quantity?: number;
  destination?: string;
  ownerId?: string;
  tags?: string[];
  listId?: string;
  /** 'active' or 'resolved' (see POST /items/{id}/resolve and /restore). */
  status?: string;
  resolvedAt?: Date;
  createdAt: Date;
  updatedAt: Date;
  owner?: any;
  list?: any;
}

export interface CreateItemRequest {
  householdId: string;
  name: string;
  description?: string;
  value?: number;
  photoUrl?: string;
  location?: string;
  locationId?: string;
  categoryId?: string;
  quantity?: number;
  destination?: string;
  ownerId?: string;
  tags?: string;
  listId?: string;
}

export interface UpdateItemRequest {
  name?: string;
  description?: string;
  value?: number;
  photoUrl?: string;
  location?: string;
  locationId?: string;
  categoryId?: string;
  quantity?: number;
  destination?: string;
  ownerId?: string;
  tags?: string;
  listId?: string;
}
