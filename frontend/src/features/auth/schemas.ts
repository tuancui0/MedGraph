import type { FieldValues, Path, UseFormSetError } from 'react-hook-form';
import { z } from 'zod';
import { ApiError } from '../../api/client';

// The content security policy forbids generating code at run time.
z.config({ jitless: true });

// These mirror the server's rules; the server remains the authority.
export const passwordRule = z
  .string()
  .min(10, 'Use at least 10 characters.')
  .max(128, 'Use at most 128 characters.')
  .regex(/[A-Z]/, 'Add an upper-case letter.')
  .regex(/[a-z]/, 'Add a lower-case letter.')
  .regex(/[0-9]/, 'Add a digit.');

const email = z.string().trim().min(1, 'Enter your email.').max(256).pipe(z.email('Enter a valid email address.'));

export const loginSchema = z.object({ email, password: z.string().min(1, 'Enter your password.').max(128) });

export const displayName = z.string().trim().min(1, 'Enter your name.').max(100, 'Use at most 100 characters.');

export const registerSchema = z
  .object({ displayName, email, password: passwordRule, confirm: z.string() })
  .refine((v) => v.password === v.confirm, { path: ['confirm'], message: 'The passwords do not match.' });

export const passwordChangeSchema = z
  .object({ currentPassword: z.string().min(1, 'Enter your current password.'), newPassword: passwordRule, confirm: z.string() })
  .refine((v) => v.newPassword === v.confirm, { path: ['confirm'], message: 'The passwords do not match.' })
  .refine((v) => v.newPassword !== v.currentPassword, { path: ['newPassword'], message: 'Choose a different password.' });

export type LoginValues = z.infer<typeof loginSchema>;
export type RegisterValues = z.infer<typeof registerSchema>;
export type PasswordChangeValues = z.infer<typeof passwordChangeSchema>;

/** Places the server's field errors next to the matching inputs. */
export function applyServerErrors<T extends FieldValues>(error: unknown, setError: UseFormSetError<T>, fields: Path<T>[]) {
  if (!(error instanceof ApiError)) return;
  for (const field of fields) {
    const messages = error.fields[field];
    if (messages?.length) setError(field, { message: messages.join(' ') });
  }
}
