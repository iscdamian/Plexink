import * as Toast from '@radix-ui/react-toast';
import { CheckCircle2, Info, X, XCircle } from 'lucide-react';
import { dismissToast, useToasts } from '@/lib/toast';
import { useT } from '@/lib/i18n/I18nProvider';
import { cn } from '@/lib/cn';

export function Toaster() {
  const toasts = useToasts();
  const { t } = useT();
  return (
    <Toast.Provider swipeDirection="down" duration={5000}>
      {toasts.map((item) => {
        const Icon = item.variant === 'success' ? CheckCircle2 : item.variant === 'error' ? XCircle : Info;
        return (
          <Toast.Root
            key={item.id}
            duration={item.duration ?? (item.actions?.length ? 8000 : 5000)}
            type={item.variant === 'error' ? 'foreground' : 'background'}
            onOpenChange={(open) => !open && dismissToast(item.id)}
            className="animate-in pointer-events-auto flex w-full items-start gap-3 rounded-2xl border border-line bg-surface p-4 text-fg shadow-xl"
          >
            <Icon
              className={cn(
                'mt-0.5 h-5 w-5 shrink-0',
                item.variant === 'success' && 'text-success',
                item.variant === 'error' && 'text-danger',
                item.variant === 'info' && 'text-muted',
              )}
              aria-hidden
            />
            <div className="min-w-0 flex-1">
              <Toast.Title className="text-sm font-semibold">{item.title}</Toast.Title>
              {item.description && <Toast.Description className="mt-0.5 truncate text-xs text-muted">{item.description}</Toast.Description>}
              {item.actions && item.actions.length > 0 && (
                <div className="mt-2 flex flex-wrap gap-2">
                  {item.actions.map((action) => (
                    <Toast.Action key={action.label} altText={action.label} asChild>
                      <button
                        type="button"
                        className="min-h-9 rounded-lg bg-surface-2 px-3 text-sm font-semibold hover:bg-line"
                        onClick={() => {
                          action.onClick();
                          dismissToast(item.id);
                        }}
                      >
                        {action.label}
                      </button>
                    </Toast.Action>
                  ))}
                </div>
              )}
            </div>
            <Toast.Close className="-m-1 inline-flex h-9 w-9 items-center justify-center rounded-lg text-muted hover:bg-surface-2" aria-label={t.common.close}>
              <X className="h-4 w-4" aria-hidden />
            </Toast.Close>
          </Toast.Root>
        );
      })}
      <Toast.Viewport className="fixed inset-x-0 bottom-20 z-[60] mx-auto flex w-full max-w-md flex-col gap-2 px-4 outline-none md:bottom-6 md:right-6 md:left-auto md:mx-0" />
    </Toast.Provider>
  );
}
