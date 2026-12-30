"use client";

export default function GlobalError({ reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return (
    <html lang="pt-BR">
      <body>
        <main className="shell catalog-page">
          <h1>Não foi possível carregar a loja agora</h1>
          <p>Ocorreu uma falha temporária ao processar a página. Tente novamente em instantes.</p>
          <button type="button" className="button" onClick={reset}>Tentar novamente</button>
        </main>
      </body>
    </html>
  );
}
