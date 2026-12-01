import { useMutation, useQueryClient } from '@tanstack/react-query';
import { MailCheck } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Navigate, useNavigate, useSearchParams } from 'react-router';
import { Logo } from '@/components/layout/Logo';
import { LanguageToggle } from '@/components/LanguageToggle';
import { Button, Input, Notice, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import type { VerifyResponse } from '@/lib/api/types';
import { ME_KEY, safeReturnPath, useMe } from '@/app/auth';

// Moves focus to the code field once it mounts (after the email was sent). Stable so it runs once.
const focusOnMount = (el: HTMLInputElement | null) => el?.focus();

export function AuthShell({ children }: { children: React.ReactNode }) {
  return (
    <div className="flex min-h-dvh flex-col bg-bg text-fg">
      <header className="mx-auto flex w-full max-w-5xl items-center justify-between px-5 py-3">
        <Logo />
        <LanguageToggle />
      </header>
      <main className="flex flex-1 items-start justify-center px-5 pt-8 pb-16 sm:items-center sm:pt-0">
        <div className="w-full max-w-sm rounded-card border border-line bg-surface p-6 shadow-sm sm:p-8">{children}</div>
      </main>
    </div>
  );
}

export function useCompleteSignIn() {
  const qc = useQueryClient();
  const navigate = useNavigate();
  const { setLang } = useT();
  return (res: VerifyResponse, fallbackPath?: string | null) => {
    qc.setQueryData(ME_KEY, res.user);
    setLang(res.user.preferredLanguage === 'Es' ? 'es' : 'en');
    navigate(safeReturnPath(res.returnPath ?? fallbackPath), { replace: true });
  };
}

export default function SignInPage() {
  const { t, apiLanguage } = useT();
  const [params] = useSearchParams();
  const returnPath = params.get('next');
  const me = useMe();
  const complete = useCompleteSignIn();
  const [email, setEmail] = useState('');
  const [code, setCode] = useState('');

  const send = useMutation({
    mutationFn: () => api.magicLink({ email: email.trim(), language: apiLanguage, returnPath: safeReturnPath(returnPath) }),
  });
  const verify = useMutation({
    mutationFn: () => api.verify({ email: email.trim(), code: code.trim() }),
    onSuccess: (res) => complete(res, returnPath),
  });
  const dev = useMutation({
    mutationFn: () => api.devSignIn({ email: email.trim(), language: apiLanguage }),
    onSuccess: (res) => complete(res, returnPath),
  });

  if (me.isPending) return <Spinner />;
  if (me.data) return <Navigate to={safeReturnPath(returnPath)} replace />;

  const onSend = (e: FormEvent) => {
    e.preventDefault();
    send.mutate();
  };
  const onVerify = (e: FormEvent) => {
    e.preventDefault();
    verify.mutate();
  };

  if (send.data) {
    return (
      <AuthShell>
        <div className="flex flex-col gap-4">
          <MailCheck className="h-10 w-10 text-accent" aria-hidden />
          <div>
            <h1 className="text-xl font-bold">{t.auth.checkEmail}</h1>
            <p className="mt-1 text-sm text-muted">
              {t.auth.sentTo(email)} {t.auth.expires(send.data.expiresInMinutes)}
            </p>
          </div>
          <form onSubmit={onVerify} className="flex flex-col gap-3" noValidate>
            <Input
              label={t.auth.code}
              inputMode="numeric"
              autoComplete="one-time-code"
              pattern="[0-9]*"
              maxLength={send.data.codeLength}
              value={code}
              onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
              className="text-center font-mono text-2xl tracking-[0.5em]"
              ref={focusOnMount}
            />
            {verify.error && <Notice tone="danger">{errorMessage(verify.error, t)}</Notice>}
            <Button type="submit" size="lg" loading={verify.isPending} disabled={code.length !== send.data.codeLength}>
              {t.auth.verify}
            </Button>
          </form>
          <Button
            variant="ghost"
            onClick={() => {
              send.reset();
              verify.reset();
              setCode('');
            }}
          >
            {t.auth.useDifferent}
          </Button>
        </div>
      </AuthShell>
    );
  }

  return (
    <AuthShell>
      <h1 className="text-2xl font-bold tracking-tight">{t.auth.title}</h1>
      <p className="mt-1 mb-6 text-sm text-muted">{t.auth.subtitle}</p>
      <form onSubmit={onSend} className="flex flex-col gap-3" noValidate>
        <Input
          label={t.auth.email}
          type="email"
          autoComplete="email"
          inputMode="email"
          required
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          error={fieldError(send.error, 'email')}
        />
        {send.error && !fieldError(send.error, 'email') && <Notice tone="danger">{errorMessage(send.error, t)}</Notice>}
        <Button type="submit" size="lg" loading={send.isPending} disabled={!email.includes('@')}>
          {t.auth.sendLink}
        </Button>
      </form>
      {import.meta.env.DEV && (
        <div className="mt-6 border-t border-dashed border-line pt-4">
          <Button variant="outline" className="w-full" loading={dev.isPending} disabled={!email.includes('@')} onClick={() => dev.mutate()}>
            {t.auth.devSignIn}
          </Button>
          <p className="mt-1.5 text-center text-xs text-muted">{t.auth.devHint}</p>
          {dev.error && <Notice tone="danger" className="mt-2">{errorMessage(dev.error, t)}</Notice>}
        </div>
      )}
    </AuthShell>
  );
}
