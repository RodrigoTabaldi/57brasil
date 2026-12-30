"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import Link from "next/link";
import { Search } from "lucide-react";

type Suggestion = { id: string; name: string; slug: string; group: string; groupSlug: string };

export function SearchBox() {
  const router = useRouter();
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<Suggestion[]>([]);
  const [active, setActive] = useState(-1);
  const [loading, setLoading] = useState(false);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    if (query.trim().length < 2) { setLoading(false); return; }
    const controller = new AbortController();
    const timer = setTimeout(async () => {
      setLoading(true);
      try {
        const response = await fetch(`/api/v1/catalog-items?q=${encodeURIComponent(query.trim())}`, { signal: controller.signal });
        if (!response.ok) throw new Error("Busca indisponível");
        const data = await response.json() as { items: Suggestion[] };
        if (controller.signal.aborted) return;
        setItems(data.items.slice(0, 5));
        setOpen(true);
        setActive(-1);
      } catch {
        if (!controller.signal.aborted) { setItems([]); setOpen(false); }
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    }, 250);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [query]);

  function keyDown(event: React.KeyboardEvent<HTMLInputElement>) {
    if (event.key === "Escape") { setOpen(false); setActive(-1); }
    else if (event.key === "ArrowDown" && items.length) { event.preventDefault(); setOpen(true); setActive(index => (index + 1) % items.length); }
    else if (event.key === "ArrowUp" && items.length) { event.preventDefault(); setOpen(true); setActive(index => index <= 0 ? items.length - 1 : index - 1); }
    else if (event.key === "Enter" && open && active >= 0) { event.preventDefault(); router.push(`/tipos/${items[active].slug}`); setOpen(false); }
  }

  return <form className="search search-wrapper" action="/produtos" role="search">
    <label className="sr-only" htmlFor="search">Buscar peças cadastradas</label>
    <input id="search" name="q" type="search" value={query} onChange={event => { setItems([]); setOpen(false); setActive(-1); setLoading(false); setQuery(event.target.value); }} onKeyDown={keyDown}
      onFocus={() => { if (items.length) setOpen(true); }} onBlur={() => setTimeout(() => setOpen(false), 150)}
      placeholder="Ex.: filtro de óleo…" autoComplete="off" role="combobox" aria-autocomplete="list" aria-expanded={open}
      aria-controls="search-suggestions" aria-activedescendant={active >= 0 ? `suggestion-${active}` : undefined} />
    <button type="submit" aria-label="Buscar"><Search size={21} aria-hidden="true" /></button>
    {open && <ul className="suggestions" id="search-suggestions" role="listbox">{items.length === 0
      ? <li className="suggestion-empty">Nenhuma peça encontrada</li>
      : items.map((item, index) => <li role="option" aria-selected={index === active} id={`suggestion-${index}`} key={item.id}><Link href={`/tipos/${item.slug}`}>{item.name}<small>{item.group}</small></Link></li>)}</ul>}
    <span className="sr-only" aria-live="polite">{loading ? "Buscando…" : open ? `${items.length} sugestões encontradas` : ""}</span>
  </form>;
}
