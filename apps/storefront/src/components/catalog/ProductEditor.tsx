"use client";

import { useState } from "react";

export type AdminProductRecord = {
  id: string; name: string; slug: string; sku: string; price: number; published: boolean; inactive: boolean;
  brandId: string; categoryId: string; manufacturerCode: string | null; shortDescription: string | null; description: string | null;
  priceSourceReference: string | null; stockSourceReference: string | null; compatibilitySourceReference: string | null;
  vehicleFamilies: string[];
  supplierConfirmedAt: string | null; applicationNotes: string | null;
  weightKg: number | null; heightCm: number | null; widthCm: number | null; lengthCm: number | null; available: number; imageUrl: string | null; images: { id: string; url: string; altText: string; sortOrder: number }[];
};
type Brand = { id: string; name: string };

export function ProductEditor({ product, brands, categories, onSaved }: { product: AdminProductRecord; brands: Brand[]; categories: Brand[]; onSaved: () => Promise<void> }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  async function save(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true); setError("");
    const form = event.currentTarget;
    const data = new FormData(form);
    let productSaved = false;
    const number = (name: string) => data.get(name) ? Number(data.get(name)) : null;
    const body = {
      name: String(data.get("name") ?? "").trim(), slug: String(data.get("slug") ?? "").trim(), sku: String(data.get("sku") ?? "").trim(),
      brandId: String(data.get("brandId") ?? ""), categoryId: String(data.get("categoryId") ?? ""), manufacturerCode: String(data.get("manufacturerCode") ?? "").trim(),
      shortDescription: String(data.get("shortDescription") ?? "").trim(), description: String(data.get("description") ?? "").trim(),
      priceSourceReference: String(data.get("priceSourceReference") ?? "").trim(),
      compatibilitySourceReference: String(data.get("compatibilitySourceReference") ?? "").trim(),
      vehicleFamilies: data.getAll("vehicleFamilies").map(String),
      applicationNotes: String(data.get("applicationNotes") ?? "").trim(),
      supplierConfirmedAt: data.get("supplierConfirmedAt") ? new Date(String(data.get("supplierConfirmedAt"))).toISOString() : null,
      price: number("price"), weightKg: number("weightKg"), heightCm: number("heightCm"), widthCm: number("widthCm"), lengthCm: number("lengthCm"),
    };
    try {
      const response = await fetch(`/api/v1/admin/products/${product.id}`, { method: "PATCH", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
      if (!response.ok) throw new Error();
      productSaved = true;
      const imageUrl = String(data.get("imageUrl") ?? "").trim();
      if (imageUrl) {
        const imageResponse = await fetch(`/api/v1/admin/products/${product.id}/images`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ url: imageUrl, altText: String(data.get("imageAltText") ?? "").trim() || `Imagem de ${product.name}`, sortOrder: Math.max(-1, ...product.images.map(image => image.sortOrder)) + 1 }) });
        if (!imageResponse.ok) { await onSaved(); setError("Dados salvos, mas não foi possível anexar a imagem. Confira se a URL HTTPS está acessível."); return; }
        (form.elements.namedItem("imageUrl") as HTMLInputElement).value = "";
        (form.elements.namedItem("imageAltText") as HTMLInputElement).value = "";
      }
      await onSaved();
    } catch (reason) { setError(productSaved ? "Dados salvos, mas não foi possível anexar a imagem. Confira se a URL HTTPS está acessível." : "Não foi possível salvar. Confira SKU, marca, preço, medidas e referências dos documentos."); }
    finally { setBusy(false); }
  }
  async function removeImage(imageId: string) {
    if (!window.confirm("Remover esta imagem do produto?")) return;
    setBusy(true); setError("");
    try {
      const response = await fetch(`/api/v1/admin/products/${product.id}/images/${imageId}`, { method: "DELETE" });
      if (!response.ok) throw new Error();
      await onSaved();
    } catch { setError("Não foi possível remover a imagem."); }
    finally { setBusy(false); }
  }
  async function moveImage(index: number, direction: number) {
    const images = [...product.images];
    const destination = index + direction;
    if (destination < 0 || destination >= images.length) return;
    [images[index], images[destination]] = [images[destination], images[index]];
    setBusy(true); setError("");
    try {
      const response = await fetch(`/api/v1/admin/products/${product.id}/images/order`, { method: "PUT", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ imageIds: images.map(image => image.id) }) });
      if (!response.ok) throw new Error();
      await onSaved();
    } catch { setError("Não foi possível reordenar as imagens. Atualize a página e tente novamente."); }
    finally { setBusy(false); }
  }
  return <details className="admin-product-editor"><summary>Editar dados do produto</summary>
    <form onSubmit={event => void save(event)}><div className="admin-grid">
      <label>Nome<input name="name" defaultValue={product.name} maxLength={120} required /></label>
      <label>Slug<input name="slug" defaultValue={product.slug} maxLength={180} pattern="[a-z0-9]+(-[a-z0-9]+)*" required /></label>
      <label>Categoria<select name="categoryId" defaultValue={product.categoryId} required><option value="">Selecione</option>{categories.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
      <label>SKU real<input name="sku" defaultValue={product.sku} maxLength={80} required /></label>
      <label>Marca<select name="brandId" defaultValue={brands.some(item => item.id === product.brandId) ? product.brandId : ""} required><option value="">Selecione a marca real</option>{brands.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
      <label>Código do fabricante<input name="manufacturerCode" defaultValue={product.manufacturerCode ?? ""} maxLength={100} /></label>
      <label>Preço (R$)<input name="price" type="number" min="0" max="9999999999.99" step="0.01" defaultValue={product.price} required /></label>
      <label>Documento do preço<input name="priceSourceReference" defaultValue={product.priceSourceReference ?? ""} minLength={5} maxLength={200} placeholder="Ex.: tabela 2026, página 4…" /></label>
      <label>Documento da aplicação veicular<input name="compatibilitySourceReference" defaultValue={product.compatibilitySourceReference ?? ""} minLength={5} maxLength={200} placeholder="Ex.: catálogo fabricante, página 8…" /></label>
      <fieldset><legend>Tipos de veículo confirmados pelo documento</legend>{[["carro", "Carro"], ["moto", "Moto"], ["caminhao", "Caminhão"]].map(([value, label]) => <label key={value}><input type="checkbox" name="vehicleFamilies" value={value} defaultChecked={product.vehicleFamilies?.includes(value) ?? false} /> {label}</label>)}</fieldset>
      <label>Aplicação informada<textarea name="applicationNotes" defaultValue={product.applicationNotes ?? ""} maxLength={500} /></label>
      <label>Data da confirmação<input name="supplierConfirmedAt" type="date" defaultValue={product.supplierConfirmedAt?.slice(0, 10) ?? ""} /></label>
      <label>Peso (kg)<input name="weightKg" type="number" min="0.001" step="0.001" defaultValue={product.weightKg ?? ""} /></label>
      <label>Altura (cm)<input name="heightCm" type="number" min="0.01" step="0.01" defaultValue={product.heightCm ?? ""} /></label>
      <label>Largura (cm)<input name="widthCm" type="number" min="0.01" step="0.01" defaultValue={product.widthCm ?? ""} /></label>
      <label>Comprimento (cm)<input name="lengthCm" type="number" min="0.01" step="0.01" defaultValue={product.lengthCm ?? ""} /></label>
      <label>Resumo<input maxLength={1000} name="shortDescription" defaultValue={product.shortDescription ?? ""} /></label>
      <label>Descrição completa<textarea name="description" defaultValue={product.description ?? ""} /></label>
      <label>Adicionar imagem (URL HTTPS)<input name="imageUrl" type="url" pattern="https://.+" maxLength={500} placeholder="https://exemplo.com/imagem.jpg" /></label>
      <label>Texto alternativo da imagem<input name="imageAltText" maxLength={200} placeholder={`Imagem de ${product.name}`} /></label>
    </div><button className="button" type="submit" disabled={busy}>{busy ? "Salvando…" : "Salvar dados"}</button>{error && <p role="alert">{error}</p>}</form>
    {product.images.length > 0 && <section><h3>Imagens cadastradas</h3><ul>{product.images.map((image, index) => <li key={image.id}><a href={image.url} target="_blank" rel="noreferrer">{image.altText}</a> <button type="button" disabled={busy || index === 0} onClick={() => void moveImage(index, -1)} aria-label={`Mover ${image.altText} para cima`}>Subir</button> <button type="button" disabled={busy || index === product.images.length - 1} onClick={() => void moveImage(index, 1)} aria-label={`Mover ${image.altText} para baixo`}>Descer</button> <button type="button" disabled={busy} onClick={() => void removeImage(image.id)}>Remover imagem</button></li>)}</ul></section>}
  </details>;
}
