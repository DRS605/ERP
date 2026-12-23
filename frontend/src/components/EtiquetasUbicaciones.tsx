import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { cuantasEtiquetas, type EtiquetasPrevistas } from "../lib/etiquetas";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { PosicionYMuestra, SelectorFormatoEtiqueta, useFormatosEtiquetas } from "./HojaEtiquetas";
import { Modal } from "./Modal";

const RECORDADO = "etiquetas.ubicaciones";
function formatoRecordado() {
  try {
    return localStorage.getItem(RECORDADO) || "70x37";
  } catch {
    return "70x37";
  }
}

/** Etiquetas para las estanterías, con el código de cada ubicación en grande y en código de barras. */
export function EtiquetasUbicaciones({ almacenId, ubicaciones, onCerrar }: { almacenId: string; /** Null = todas las que están en uso. */ ubicaciones: string[] | null; onCerrar: () => void }) {
  const formatos = useFormatosEtiquetas();
  const [o, setO] = useState({ formato: formatoRecordado(), posicion: 1, copias: "1", conAlmacen: true });
  const [vista, setVista] = useState<EtiquetasPrevistas | null>(null);
  const [error, setError] = useState("");
  const cuerpo = useMemo(() => JSON.stringify({ almacenId, ubicaciones, formato: o.formato, posicion: o.posicion, copias: Number(o.copias) || 0, conAlmacen: o.conAlmacen }), [almacenId, ubicaciones, o]);

  useEffect(() => {
    let vivo = true;
    const espera = setTimeout(() => {
      api.post<EtiquetasPrevistas>("/inventario/ubicaciones/etiquetas/muestra", JSON.parse(cuerpo))
        .then((v) => { if (vivo) { setVista(v ?? null); setError(""); } })
        .catch((e: Error) => { if (vivo) { setVista(null); setError(e.message || "No se pudieron preparar las etiquetas."); } });
    }, 300);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [cuerpo]);

  async function imprimir() {
    await descargarListado("/inventario/ubicaciones/etiquetas/pdf", `etiquetas-ubicaciones-${hoyIso().replace(/-/g, "")}.pdf`, JSON.parse(cuerpo));
    try {
      localStorage.setItem(RECORDADO, o.formato);
    } catch {
      // Sin almacenamiento, no se recuerda.
    }
    onCerrar();
  }

  const hoja = { prefijo: "eu", formatos, formato: o.formato, posicion: o.posicion, onCambio: (c: Partial<{ formato: string; posicion: number }>) => setO((x) => ({ ...x, ...c })) };
  const enHojas = formatos.some((f) => f.codigo === o.formato && !f.esRollo);
  return (
    <Modal titulo="Etiquetas de ubicaciones" ancho={760} onGuardar={imprimir} onCerrar={onCerrar} textoGuardar="Imprimir etiquetas">
      <div className="dialogo-etiquetas">
        <div className="cabecera-pedido">
          <SelectorFormatoEtiqueta {...hoja} />
          <div>
            <label htmlFor="eu_copias">Copias de cada una</label>
            <input id="eu_copias" type="number" min={1} max={10} step={1} value={o.copias} onChange={(e) => setO((x) => ({ ...x, copias: e.target.value }))} />
          </div>
        </div>
        <div className="opciones-etiquetas">
          <label className="casilla"><input type="checkbox" checked={o.conAlmacen} onChange={(e) => setO((x) => ({ ...x, conAlmacen: e.target.checked }))} /> Nombre del almacén</label>
        </div>
        <PosicionYMuestra {...hoja} muestra={vista?.muestra} vacio={error ? "Sin etiquetas." : "Preparando…"} />
        {error && <p className="aviso error" role="alert">{error}</p>}
        {vista && <p className="resumen-etiquetas" aria-live="polite"><strong>{cuantasEtiquetas(vista.etiquetas)}</strong>{enHojas && ` en ${vista.hojas === 1 ? "1 hoja" : `${vista.hojas} hojas`}`}</p>}
        {(vista?.avisos ?? []).map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      </div>
    </Modal>
  );
}
