import { Injectable } from '@angular/core';
import { createClient, SupabaseClient, User } from '@supabase/supabase-js';
import { environment } from '../../../environments/environment';
import { BehaviorSubject, Observable } from 'rxjs';

@Injectable({
  providedIn: 'root'
})
export class SupabaseService {
  private supabase: SupabaseClient;
  private currentUserSubject = new BehaviorSubject<User | null>(null);
  public currentUser$ = this.currentUserSubject.asObservable();

  constructor() {
    this.supabase = createClient(
      environment.supabase_url,
      environment.supabase_anonKey
    );

    // Carrega sessão existente
    this.loadSession();

    // Listen auth changes
    this.supabase.auth.onAuthStateChange((event, session) => {
      this.currentUserSubject.next(session?.user ?? null);
    });
  }

  private async loadSession() {
    const { data } = await this.supabase.auth.getSession();
    this.currentUserSubject.next(data.session?.user ?? null);
  }

  async signUp(email: string, password: string, name: string) {
    const { data, error } = await this.supabase.auth.signUp({
      email,
      password,
      options: {
        data: {
          name
        }
      }
    });

    if (error) throw error;
    return data;
  }

  async signIn(email: string, password: string) {
    const { data, error } = await this.supabase.auth.signInWithPassword({
      email,
      password
    });

    if (error) throw error;
    return data;
  }

  async signOut() {
    const { error } = await this.supabase.auth.signOut();
    if (error) throw error;
  }

  async resetPasswordForEmail(email: string) {
    const redirectTo = `${window.location.origin}/update-password`;
    const { error } = await this.supabase.auth.resetPasswordForEmail(email, { redirectTo });
    if (error) throw error;
  }

  async updatePassword(newPassword: string) {
    const { error } = await this.supabase.auth.updateUser({ password: newPassword });
    if (error) throw error;
  }

  async getSession() {
    const { data } = await this.supabase.auth.getSession();
    return data.session;
  }

  async getAccessToken(): Promise<string | null> {
    const session = await this.getSession();
    return session?.access_token ?? null;
  }

  getCurrentUser(): User | null {
    return this.currentUserSubject.value;
  }

  // Upload de imagem — retorna o path (ex: "<householdId>/uuid.jpg"), não a URL pública.
  // O 1º segmento tem de ser o household: as policies do bucket só deixam membros ler/enviar nessa pasta.
  async uploadItemPhoto(file: File, householdId: string): Promise<string> {
    const fileExt = (file.name.split('.').pop() || 'jpg').toLowerCase();
    const filePath = `${householdId}/${crypto.randomUUID()}.${fileExt}`;

    const { error } = await this.supabase.storage
      .from('item-photos')
      .upload(filePath, file, { upsert: false, contentType: file.type || undefined });

    if (error) throw error;

    return filePath;
  }

  // Gera URLs assinadas temporárias (padrão: 1 hora) para um conjunto de paths
  async createSignedUrls(paths: string[], expiresIn = 3600): Promise<Record<string, string>> {
    const { data, error } = await this.supabase.storage
      .from('item-photos')
      .createSignedUrls(paths, expiresIn);

    if (error) throw error;

    const result: Record<string, string> = {};
    for (const entry of data ?? []) {
      if (entry.path && entry.signedUrl) {
        result[entry.path] = entry.signedUrl;
      }
    }
    return result;
  }

  // photoPath é o path retornado pelo upload (ex: "items/uuid-ts.jpg")
  async deleteItemPhoto(photoPath: string) {
    const { error } = await this.supabase.storage
      .from('item-photos')
      .remove([photoPath]);

    if (error) throw error;
  }
}
