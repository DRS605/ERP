import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { DOCUMENTOS_VENTA, estadoDeTraza, pasosDeTraza, sinEfecto, type DocumentoDeTraza, type PasoDeTraza, type TipoDocumentoVenta } from "../lib/trazaVenta";
import { Enlace } from "./Enlace";

/** Cuántos de cada clase se ven sin pedir más. */
const A_LA_VISTA = 6;

interface Props {
  tipo: TipoDocumentoVenta;
  id: string;
  /** Cambia cuando el documento cambia: se vuelve a leer. */
  version?: string;
}

/** De dónde sale un documento de venta y en qué ha acabado, del presupuesto a la factura, cada uno con su enlace. Si está solo, lo dice. */
export function TrazaDocumento({ tipo, id, version = "" }: Props) {
  const [traza, setTraza] = useState<DocumentoDeTraza[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<DocumentoDeTraza[]>(`/ventas/traza?tipo=${tipo}&id=${id}`)
      .then((l) => { if (vigente) { setTraza(Array.isArray(l) ? l : []); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [tipo, id, version]);
  const pasos = useMemo(() => pasosDeTraza(traza ?? []), [traza]);

  return (
    <section className="traza-documento" aria-label="Documentos relacionados">
      <h3 className="seccion-ficha">Documentos relacionados</h3>
      {error ? <p className="aviso error" role="alert">{error}</p> : traza === null ? <p className="muted">Cargando…</p> : traza.length <= 1 ? <p className="vacio-ficha">Todavía no sale de ningún otro documento ni ha dado lugar a otro.</p> : (
        <ol>{pasos.map((p) => <Paso key={p.tipo} paso={p} este={id} />)}</ol>
      )}
    </section>
  );
}

function Paso({ paso, este }: { paso: PasoDeTraza; este: string }) {
  const [todos, setTodos] = useState(false);
  const { uno, varios, ruta } = DOCUMENTOS_VENTA[paso.tipo];
  const n = paso.documentos.length;
  // El que se está mirando se ve siempre, aunque haya que alargar la lista hasta él.
  const hasta = todos ? n : Math.max(A_LA_VISTA, paso.documentos.findIndex((d) => d.id === este) + 1);
  return (
    <li>
      <span className="paso-traza">{n === 1 ? uno : varios}</span>
      <ul>
        {paso.documentos.slice(0, hasta).map((d) => {
          const estado = estadoDeTraza(d);
          return (
            <li key={d.id} aria-current={d.id === este ? "true" : undefined}>
              <span className="numero-traza">
                {d.id === este ? <strong className="mono entero">{d.numero}</strong> : <Enlace a={`${ruta}/${d.id}`} className="mono entero">{sinEfecto(d) ? <s>{d.numero}</s> : d.numero}</Enlace>}
                {d.referencia && <span className="dato-menor">Su ref. {d.referencia}</span>}
                {d.de.length > 0 && <span className="dato-menor">De {d.de.join(", ")}</span>}
              </span>
              <span className="fecha-traza">{fecha(d.fecha)}</span>
              <span className="estado-traza"><span className={`pill ${estado.clase}`}>{estado.nombre}</span></span>
              <span className="num">{d.base !== null && (sinEfecto(d) ? <s className="muted">{dineroEn(d.divisa).dinero(d.base)}</s> : dineroEn(d.divisa).dinero(d.base))}</span>
            </li>
          );
        })}
      </ul>
      {n > hasta && <button type="button" className="btn small terciario" onClick={() => setTodos(true)}>Ver {varios === "Cartas de porte" || varios === "Facturas" || varios === "Rectificativas" ? "las" : "los"} {n}</button>}
    </li>
  );
}
