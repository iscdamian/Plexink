import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef } from 'react';
import { useSearchParams } from 'react-router';
import { ButtonLink, Notice, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { AuthShell, useCompleteSignIn } from './SignInPage';

export default function VerifyPage() {
  const { t } = useT();
  const [params] = useSearchParams();
  const token = params.get('token');
  const complete = useCompleteSignIn();
  const started = useRef(false);
  const verify = useMutation({
    mutationFn: (value: string) => api.verify({ token: value }),
    onSuccess: (res) => complete(res),
  });

  useEffect(() => {
    // Tokens are single-use, so guard against StrictMode's double effect run.
    if (!token || started.current) return;
    started.current = true;
    verify.mutate(token);
  }, [token, verify]);

  return (
    <AuthShell>
      {verify.isError || !token ? (
        <div className="flex flex-col gap-4">
          <h1 className="text-xl font-bold">{t.auth.verifyFailed}</h1>
          <Notice tone="danger">{token ? errorMessage(verify.error, t) : t.errors.invalidToken}</Notice>
          <ButtonLink to="/signin">{t.auth.tryAgain}</ButtonLink>
        </div>
      ) : (
        <Spinner label={t.auth.verifying} />
      )}
    </AuthShell>
  );
}
