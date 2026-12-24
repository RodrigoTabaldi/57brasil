"use client";

import { useEffect, useRef, useState } from "react";

export function PrivacyNotice() {
  const dialog = useRef<HTMLDialogElement>(null);
  const [acknowledged, setAcknowledged] = useState(false);

  useEffect(() => {
    const notice = dialog.current;
    if (!notice) return;
    if (!notice.open) notice.showModal();
    return () => { if (notice.open) notice.close(); };
  }, []);

  function acknowledge() {
    setAcknowledged(true);
    dialog.current?.close();
  }

  return <>{acknowledged && <button type="button" className="privacy-notice-reopen" onClick={() => { if (dialog.current && !dialog.current.open) dialog.current.showModal(); }}>Privacidade</button>}<dialog ref={dialog} className="privacy-notice" aria-labelledby="privacy-notice-title" aria-describedby="privacy-notice-description" onCancel={event => event.preventDefault()}>
    <h2 id="privacy-notice-title">Aviso de privacidade</h2>
    <p id="privacy-notice-description">Usamos dados para cuidar da sua conta e atender suas solicitações. Também usamos um cookie necessário para manter seu acesso.</p>
    <p>Antes de continuar, leia o <a href="/privacidade" target="_blank" rel="noopener noreferrer">aviso de privacidade (abre em nova aba)</a> para conhecer os detalhes e seus direitos.</p>
    <button type="button" className="button" onClick={acknowledge} autoFocus>Li e estou ciente</button>
  </dialog></>;
}
