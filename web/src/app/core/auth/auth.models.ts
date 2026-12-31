export interface AccountDto {
  userId: string;
  email: string | null;
  displayName: string;
  roles: string[];
  emailConfirmed: boolean;
  twoFactorEnabled: boolean;
}

export interface SessionStatus {
  authenticated: boolean;
  account: AccountDto | null;
}

export interface LoginResponse {
  status: 'authenticated' | 'mfaRequired' | 'mfaSetupRequired';
  account: AccountDto | null;
  mfaTicket: string | null;
  expiresAt: string | null;
}

export interface MfaSetupInfo {
  sharedKey: string;
  otpauthUri: string;
}

export interface MfaEnableResponse {
  status: 'authenticated' | 'enabled';
  account: AccountDto;
  recoveryCodes: string[] | null;
}

export interface MfaDisableResponse {
  status: 'disabled';
}

export interface MessageResponse {
  message: string;
}

export interface RegisterResponse extends MessageResponse {
  requiresEmailConfirmation: true;
}

export interface ConfirmEmailResponse extends MessageResponse {
  confirmed: true;
}

export interface ResetPasswordResponse {
  reset: true;
}

export interface UserSessionDto {
  id: string;
  createdAt: string;
  lastSeenAt: string;
  expiresAt: string;
  current: boolean;
  userAgent: string | null;
}

export interface ReauthenticateResponse {
  reauthToken: string;
  expiresAt: string;
}
