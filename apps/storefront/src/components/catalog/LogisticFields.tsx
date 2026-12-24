"use client";

import { useState } from "react";

type Measures = { weightKg: number | null; heightCm: number | null; widthCm: number | null; lengthCm: number | null };
const presets: Record<string, Measures> = {
  PP: { lengthCm: 15, widthCm: 10, heightCm: 10, weightKg: 0.5 },
  P: { lengthCm: 25, widthCm: 20, heightCm: 15, weightKg: 1.5 },
  M: { lengthCm: 40, widthCm: 30, heightCm: 25, weightKg: 4 },
  G: { lengthCm: 60, widthCm: 40, heightCm: 35, weightKg: 8 },
  GG: { lengthCm: 90, widthCm: 50, heightCm: 45, weightKg: 15 },
};
const blank: Measures = { weightKg: null, heightCm: null, widthCm: null, lengthCm: null };

export function LogisticFields({ initial = blank }: { initial?: Measures }) {
  const [values, setValues] = useState<Measures>(initial);
  const [preset, setPreset] = useState("");
  function update(key: keyof Measures, value: string) {
    setPreset("");
    setValues(current => ({ ...current, [key]: value === "" ? null : Number(value) }));
  }
  return <fieldset><legend>Medidas para frete</legend>
    <label>Preencher com estimativa<select value={preset} onChange={event => { const key = event.target.value; setPreset(key); if (presets[key]) setValues({ ...presets[key] }); }}><option value="">Personalizado</option>{Object.keys(presets).map(key => <option key={key} value={key}>{key}</option>)}</select></label>
    <p>As medidas são estimativas. Revise peso, dimensões e restrições de transporte para cada peça.</p>
    <label>Peso (kg)<input name="weightKg" type="number" min="0.001" step="0.001" value={values.weightKg ?? ""} onChange={event => update("weightKg", event.target.value)} /></label>
    <label>Altura (cm)<input name="heightCm" type="number" min="0.01" step="0.01" value={values.heightCm ?? ""} onChange={event => update("heightCm", event.target.value)} /></label>
    <label>Largura (cm)<input name="widthCm" type="number" min="0.01" step="0.01" value={values.widthCm ?? ""} onChange={event => update("widthCm", event.target.value)} /></label>
    <label>Comprimento (cm)<input name="lengthCm" type="number" min="0.01" step="0.01" value={values.lengthCm ?? ""} onChange={event => update("lengthCm", event.target.value)} /></label>
  </fieldset>;
}
