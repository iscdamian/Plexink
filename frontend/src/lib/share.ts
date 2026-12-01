import { showToast } from './toast';

/** Uses the native share sheet when available, otherwise copies to the clipboard and toasts. */
export async function shareOrCopy(opts: { url: string; title?: string; text?: string; copiedMessage: string }): Promise<void> {
  if (typeof navigator.share === 'function') {
    try {
      await navigator.share({ url: opts.url, title: opts.title, text: opts.text });
      return;
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') return;
    }
  }
  await copyText(opts.url, opts.copiedMessage);
}

export async function copyText(text: string, copiedMessage: string): Promise<void> {
  try {
    await navigator.clipboard.writeText(text);
  } catch {
    const area = document.createElement('textarea');
    area.value = text;
    area.setAttribute('readonly', '');
    area.style.position = 'fixed';
    area.style.opacity = '0';
    document.body.appendChild(area);
    area.select();
    document.execCommand('copy');
    area.remove();
  }
  showToast({ title: copiedMessage, description: text, variant: 'success' });
}
