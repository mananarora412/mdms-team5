export interface User {
  id: string;
  userId: number;
  zoneId?: number;
  fullName: string;
  email?: string;
  phone?: string;
  role: string;
  status: string;
  createdAt?: string;
}

export interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
}

export interface UserRow {
  id: string;
  userId: number;
  fullName: string;
  email: string;
  phone: string;
  role: string;
  zoneName: string;
  status: string;
  createdAt: string;
  joinedYear: string;
}
