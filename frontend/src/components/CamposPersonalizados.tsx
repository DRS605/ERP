// Campos personalizados de una ficha (los que la empresa define en Personalización) y campos de serie
// que la empresa ha marcado como obligatorios (NIF, email, forma de pago, IBAN…).
import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { Campo } from "./Ficha";

export type TipoCampo = "Texto" | "TextoLargo" | "Numero" | "Fecha" | "Booleano" | "Lista";

interface CampoApi {
  id: string;
  clave: string;
  etiqueta: string;
  tipo: TipoCampo;
  obligatorio: boolean;
  orden: number;
  opciones?: string[] | null;
  valor?: string | null;
}

export interface CampoPersonalizado {
  clave: string;
  etiqueta: string;
  tipo: TipoCampo;
  obligatorio: boolean;
  opciones: string[];
}

export interface EstadoCamposPersonalizados {
  campos: CampoPersonalizado[];
  valores: Record<string, string>;
  set: (clave: string, valor: string) => void;
  revisar: () => { mensaje: string; pestana: string } | null;
  /** Guarda los valores en el tercero ya guardado (solo si la empresa tiene campos para esa ficha). */
  guardar: (id: string) => Promise<void>;
}

const esLista = (r: unknown): r is CampoApi[] => Array.isArray(r);

/**
 * Campos personalizados activos de la entidad con sus valores (los de la instancia si ya existe). En un
 * alta salen vacíos y se guardan cuando el tercero ya tiene id.
 */
export function useCamposPersonalizados(entidad: string, id: string | null | undefined, pestana = "adicionales"): EstadoCamposPersonalizados {
  const [campos, setCampos] = useState<CampoPersonalizado[]>([]);
  const [valores, setValores] = useState<Record<string, string>>({});

  useEffect(() => {
    let vigente = true;
    const ruta = id ? `/personalizacion/valores/${entidad}/${id}` : `/personalizacion/campos?entidad=${entidad}&soloActivos=true`;
    api
      .get<unknown>(ruta)
      .then((r) => {
        if (!vigente) return;
        const lista = esLista(r) ? [...r].sort((a, b) => (a.orden ?? 0) - (b.orden ?? 0)) : [];
        setCampos(lista.map((c) => ({ clave: c.clave, etiqueta: c.etiqueta, tipo: c.tipo, obligatorio: !!c.obligatorio, opciones: c.opciones ?? [] })));
        // Al recargar la misma ficha (p. ej. tras darla de alta) se conserva lo escrito.
        setValores((antes) => Object.fromEntries(lista.map((c) => [c.clave, antes[c.clave] ?? c.valor ?? ""])));
      })
      .catch(() => {
        if (vigente) setCampos([]);
      });
    return () => {
      vigente = false;
    };
  }, [entidad, id]);

  const set = (clave: string, valor: string) => setValores((v) => ({ ...v, [clave]: valor }));

  function revisar() {
    for (const c of campos) {
      const v = (valores[c.clave] ?? "").trim();
      if (c.obligatorio && v === "" && c.tipo !== "Booleano") return { mensaje: `El campo «${c.etiqueta}» es obligatorio.`, pestana };
      if (v !== "" && c.tipo === "Numero" && Number.isNaN(Number(v.replace(",", ".")))) return { mensaje: `El campo «${c.etiqueta}» debe ser un número.`, pestana };
    }
    return null;
  }

  async function guardar(idInstancia: string) {
    if (campos.length === 0) return;
    const cuerpo = Object.fromEntries(
      campos.map((c) => [c.clave, c.tipo === "Booleano" ? (valores[c.clave] === "true" ? "true" : "false") : (valores[c.clave] ?? "").trim()]),
    );
    await api.put(`/personalizacion/valores/${entidad}/${idInstancia}`, { valores: cuerpo });
  }

  return { campos, valores, set, revisar, guardar };
}

/** Pestaña «Datos adicionales»: un control por campo, según su tipo. */
export function PestanaCamposPersonalizados({ estado, prefijo }: { estado: EstadoCamposPersonalizados; prefijo: string }) {
  const { campos, valores, set } = estado;
  return (
    <div className="rejilla">
      {campos.map((c) => {
        const id = `${prefijo}_cp_${c.clave}`;
        const v = valores[c.clave] ?? "";
        if (c.tipo === "Booleano") {
          return (
            <div key={c.clave} className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor={id}>
                <input id={id} type="checkbox" checked={v === "true"} onChange={(e) => set(c.clave, e.target.checked ? "true" : "false")} />
                {c.etiqueta}
              </label>
            </div>
          );
        }
        if (c.tipo === "TextoLargo") {
          return (
            <Campo key={c.clave} etiqueta={c.etiqueta} id={id} ancho={6} obligatorio={c.obligatorio}>
              <textarea id={id} rows={3} value={v} onChange={(e) => set(c.clave, e.target.value)} />
            </Campo>
          );
        }
        if (c.tipo === "Lista") {
          return (
            <Campo key={c.clave} etiqueta={c.etiqueta} id={id} ancho={3} obligatorio={c.obligatorio}>
              <select id={id} value={v} onChange={(e) => set(c.clave, e.target.value)}>
                <option value="">{c.obligatorio ? "Selecciona una opción" : "Sin indicar"}</option>
                {c.opciones.map((o) => (
                  <option key={o} value={o}>{o}</option>
                ))}
                {v && !c.opciones.includes(v) && <option value={v}>{v}</option>}
              </select>
            </Campo>
          );
        }
        return (
          <Campo key={c.clave} etiqueta={c.etiqueta} id={id} ancho={c.tipo === "Texto" ? 3 : 2} obligatorio={c.obligatorio}>
            <input
              id={id}
              type={c.tipo === "Fecha" ? "date" : "text"}
              inputMode={c.tipo === "Numero" ? "decimal" : undefined}
              className={c.tipo === "Numero" ? "num" : undefined}
              value={v}
              onChange={(e) => set(c.clave, e.target.value)}
            />
          </Campo>
        );
      })}
    </div>
  );
}

interface CampoEstandarApi {
  clave: string;
  etiqueta: string;
  obligatorio: boolean;
}

/** Campos de serie de una entidad (nif, email, tipo, forma_pago, iban) que la empresa exige, con su etiqueta. */
export function useObligatoriosEstandar(entidad: string): Map<string, string> {
  const [obligatorios, setObligatorios] = useState<Map<string, string>>(new Map());
  useEffect(() => {
    let vigente = true;
    api
      .get<unknown>(`/personalizacion/estandar?entidad=${entidad}`)
      .then((r) => {
        if (!vigente) return;
        const lista = Array.isArray(r) ? (r as CampoEstandarApi[]) : [];
        setObligatorios(new Map(lista.filter((c) => c.obligatorio).map((c) => [c.clave, c.etiqueta])));
      })
      .catch(() => {
        if (vigente) setObligatorios(new Map());
      });
    return () => {
      vigente = false;
    };
  }, [entidad]);
  return obligatorios;
}

/**
 * Primer campo de serie obligatorio que llega vacío, con la pestaña donde se rellena; null si están todos.
 * `valores` va por clave (nif, email, tipo, forma_pago, iban) y `pestanas` dice dónde está cada uno.
 */
export function faltaObligatorio(
  obligatorios: Map<string, string>,
  valores: Record<string, string | null | undefined>,
  pestanas: Record<string, string>,
): { mensaje: string; pestana: string } | null {
  for (const [clave, etiqueta] of obligatorios) {
    if (!(clave in valores)) continue;
    if ((valores[clave] ?? "").trim() === "") {
      return { mensaje: `El campo «${etiqueta}» es obligatorio en esta empresa.`, pestana: pestanas[clave] ?? "datos" };
    }
  }
  return null;
}
