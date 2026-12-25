import { useEffect, useState } from "react";
import { useContextoDiseno } from "../lib/contextoDiseno";
import { Campo } from "./Ficha";

type Ancho = 1 | 2 | 3 | 4 | 6;

/** «12,5» → 12.5. Null si está vacío; undefined si no es un número. */
export function leerNumero(texto: string): number | null | undefined {
  const t = texto.trim().replace(",", ".");
  if (!t) return null;
  return /^-?\d+(\.\d*)?$|^-?\.\d+$/.test(t) ? Number(t) : undefined;
}
const escrito = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n).replace(".", ","));

/** Una medida: se escribe con coma y se aplica en cuanto es un número. Al salir, lo que no lo sea vuelve a como estaba. */
export function CampoMedida({ etiqueta, id, valor, onCambio, ancho = 3, porDefecto }: { etiqueta: string; id: string; valor: number | null | undefined; onCambio: (n: number | null) => void; ancho?: Ancho; /** El que vale si se deja vacío. */ porDefecto?: number }) {
  const { soloLectura } = useContextoDiseno();
  const [texto, setTexto] = useState(() => escrito(valor));
  useEffect(() => { setTexto((t) => (leerNumero(t) === (valor ?? null) ? t : escrito(valor))); }, [valor]);
  return (
    <Campo etiqueta={etiqueta} id={id} ancho={ancho}>
      <input id={id} inputMode="decimal" className="num" disabled={soloLectura} value={texto}
        onChange={(e) => {
          setTexto(e.target.value);
          const n = leerNumero(e.target.value);
          if (n !== undefined) onCambio(n ?? porDefecto ?? null);
        }}
        onBlur={() => setTexto(escrito(valor))} />
    </Campo>
  );
}

export function CampoEleccion<T extends string>({ etiqueta, id, valor, opciones, onCambio, ancho = 3 }: { etiqueta: string; id: string; valor: T; opciones: readonly (readonly [T, string])[]; onCambio: (v: T) => void; ancho?: Ancho }) {
  const { soloLectura } = useContextoDiseno();
  return (
    <Campo etiqueta={etiqueta} id={id} ancho={ancho}>
      <select id={id} disabled={soloLectura} value={valor} onChange={(e) => onCambio(e.target.value as T)}>{opciones.map(([v, nombre]) => <option key={v} value={v}>{nombre}</option>)}</select>
    </Campo>
  );
}

export function CampoCasilla({ etiqueta, valor, onCambio }: { etiqueta: string; valor: boolean; onCambio: (v: boolean) => void }) {
  const { soloLectura } = useContextoDiseno();
  return <label className="casilla"><input type="checkbox" disabled={soloLectura} checked={valor} onChange={(e) => onCambio(e.target.checked)} />{etiqueta}</label>;
}

const COLORES = [["tinta", "Texto principal"], ["gris", "Gris"], ["marca", "Color del documento"], ["rojo", "Rojo"]] as const;
const PROPIO = "propio";

/** Un color del documento o uno propio. */
export function CampoColor({ etiqueta, id, valor, onCambio, vacio, ancho = 3, soloPropio }: { etiqueta: string; id: string; valor: string | null | undefined; onCambio: (v: string | null) => void; /** Qué pasa si no se elige. */ vacio: string; ancho?: Ancho; /** Sin los del documento. */ soloPropio?: boolean }) {
  const { soloLectura } = useContextoDiseno();
  const propio = !!valor?.startsWith("#");
  return (
    <Campo etiqueta={etiqueta} id={id} ancho={ancho}>
      <div className="campo-color">
        <select id={id} disabled={soloLectura} value={propio ? PROPIO : valor ?? ""} onChange={(e) => onCambio(e.target.value === PROPIO ? "#1F4E79" : e.target.value || null)}>
          <option value="">{vacio}</option>
          {!soloPropio && COLORES.map(([v, nombre]) => <option key={v} value={v}>{nombre}</option>)}
          <option value={PROPIO}>Personalizado</option>
        </select>
        {propio && <input type="color" aria-label={`${etiqueta}: color personalizado`} disabled={soloLectura} value={valor!.length === 7 ? valor! : "#000000"} onChange={(e) => onCambio(e.target.value.toUpperCase())} />}
      </div>
    </Campo>
  );
}
