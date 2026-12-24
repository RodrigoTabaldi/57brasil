"use client";

import { useEffect, useRef, useState } from "react";

const storageKey = "57brasil-privacy-notice-v3";

export function PrivacyNotice() {
  const dialog = useRef<HTMLDialogElement>(null);
  const [acknowledged, setAcknowledged] = useState(false);

  useEffect(() => {
    let acknowledged = false;
    try { acknowledged = localStorage.getItem(storageKey) === "acknowledged"; } catch { /* The notice can still be acknowledged for this visit. */ }
    const notice = dialog.current;
    if (!notice) return;
    notice.close();
    if (!acknowledged) notice.showModal();
    else setAcknowledged(true);
  }, []);

  function acknowledge() {
    try { localStorage.setItem(storageKey, "acknowledged"); } catch { /* Storage may be unavailable. */ }
    setAcknowledged(true);
    dialog.current?.close();
  }

  return <>{acknowledged && <button type="button" className="privacy-notice-reopen" onClick={() => dialog.current?.showModal()}>Privacidade</button>}<dialog open ref={dialog} className="privacy-notice" aria-labelledby="privacy-notice-title" aria-describedby="privacy-notice-description" onCancel={event => event.preventDefault()}>
    <h2 id="privacy-notice-title">Sua privacidade importa</h2>
    <p id="privacy-notice-description">Usamos dados para cuidar da sua conta e atender suas solicitações. Também usamos um cookie necessário para manter seu acesso.</p>
    <p>Conheça os detalhes e seus direitos no <a href="/privacidade" target="_blank" rel="noopener noreferrer">aviso de privacidade (abre em nova aba)</a>.</p>
    <button type="button" className="button" onClick={acknowledge}>Li e estou ciente</button>
  </dialog></>;
}
