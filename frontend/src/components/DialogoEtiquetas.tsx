import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { Modal } from "./Modal";
import {
  consultaEtiquetas,
  descargarListado,
  nombreArchivoCorrespondencia,
  opcionesEtiquetasIniciales,
  type ClaseListado,
  type EtiquetasTerceros,
  type FormatoEtiquetas,
  type OpcionesEtiquetas,
} from "../lib/listadoTerceros";

interface Props {
  clase: ClaseListado;
  /** Filtros del listado (consulta de la API, con «?» o vacía). */
  consulta: string;
  /** Fecha del listado, para el nombre del archivo. */
  fecha: string;
  onCerrar: () => void;
}

/** «1 hoja», «3 hojas». */
const hojas = (n: number) => `${n} ${n === 1 ? "hoja" : "hojas"}`;
const etiquetas = (n: number) => `${n} ${n === 1 ? "etiqueta" : "etiquetas"}`;

/**
 * Etiquetas de correspondencia de los terceros del listado: formato de la hoja A4, dirección fiscal o de envío,
 * «A/A» la persona de contacto, nombre comercial, copias y la posición de la primera etiqueta (se elige pulsando
 * en la hoja, para aprovechar una empezada). Enseña cuántas salen, en cuántas hojas, cuáles se quedan fuera por no
 * tener dirección y cómo queda la primera.
 */
export function DialogoEtiquetas({ clase, consulta, fecha, onCerrar }: Props) {
  const [o, setO] = useState<OpcionesEtiquetas>(opcionesEtiquetasIniciales);
  const [formatos, setFormatos] = useState<FormatoEtiquetas[]>([]);
  const [vista, setVista] = useState<EtiquetasTerceros | null>(null);
  const [error, setError] = useState("");

  const ruta = consultaEtiquetas(consulta, o);

  useEffect(() => {
    let vivo = true;
    api
      .get<FormatoEtiquetas[]>("/informes/terceros/etiquetas/formatos")
      .then((f) => vivo && setFormatos(f ?? []))
      .catch(() => vivo && setFormatos([]));
    return () => {
      vivo = false;
    };
  }, []);

  useEffect(() => {
    let vivo = true;
    const espera = setTimeout(() => {
      api
        .get<EtiquetasTerceros>(`/informes/terceros/etiquetas${ruta}`)
        .then((v) => {
          if (!vivo) return;
          setVista(v ?? null);
          setError("");
        })
        .catch((e: Error) => vivo && setError(e.message || "No se pudieron preparar las etiquetas."));
    }, 200);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [ruta]);

  const formato = formatos.find((f) => f.codigo === o.formato) ?? vista?.formato ?? null;
  const cambiar = <K extends keyof OpcionesEtiquetas>(clave: K, valor: OpcionesEtiquetas[K]) => setO((x) => ({ ...x, [clave]: valor }));

  function elegirFormato(codigo: string) {
    const nuevo = formatos.find((f) => f.codigo === codigo);
    // La posición de partida tiene que caber en la hoja nueva.
    setO((x) => ({ ...x, formato: codigo, posicion: nuevo && x.posicion > nuevo.porHoja ? 1 : x.posicion }));
  }

  async function imprimir() {
    if (!vista || vista.etiquetas.length === 0) throw new Error("Ningún tercero del listado tiene dirección para la etiqueta.");
    await descargarListado(`/informes/terceros/etiquetas/pdf${ruta}`, nombreArchivoCorrespondencia("etiquetas", clase, fecha));
    onCerrar();
  }

  const muestra = vista?.etiquetas[0];
  const sinDireccion = vista?.sinDireccion ?? [];
  return (
    <Modal titulo="Etiquetas de correspondencia" onGuardar={imprimir} onCerrar={onCerrar} textoGuardar="Imprimir etiquetas">
      <div className="dialogo-etiquetas">
        <div className="rejilla">
          <div className="campo ancho-6">
            <label htmlFor="et_formato">Hoja de etiquetas</label>
            <select id="et_formato" value={o.formato} onChange={(e) => elegirFormato(e.target.value)}>
              {(formatos.length ? formatos : formato ? [formato] : []).map((f) => (
                <option key={f.codigo} value={f.codigo}>{f.nombre}</option>
              ))}
            </select>
          </div>
          <div className="campo ancho-4">
            <label id="et_direccion">Dirección</label>
            <div className="segmentado" role="group" aria-labelledby="et_direccion">
              {(["Fiscal", "Envio"] as const).map((d) => (
                <button key={d} type="button" className={o.direccion === d ? "activo" : ""} aria-pressed={o.direccion === d} onClick={() => cambiar("direccion", d)}>
                  {d === "Fiscal" ? "Fiscal" : "De envío"}
                </button>
              ))}
            </div>
          </div>
          <div className="campo">
            <label htmlFor="et_copias">Copias de cada una</label>
            <input id="et_copias" type="number" min={1} max={10} value={o.copias}
              onChange={(e) => cambiar("copias", Math.min(10, Math.max(1, Number(e.target.value) || 1)))} />
          </div>
        </div>
        <div className="opciones-etiquetas">
          <label className="casilla">
            <input type="checkbox" checked={o.conContacto} onChange={(e) => cambiar("conContacto", e.target.checked)} />
            A/A persona de contacto
          </label>
          <label className="casilla">
            <input type="checkbox" checked={o.nombreComercial} onChange={(e) => cambiar("nombreComercial", e.target.checked)} />
            Con el nombre comercial
          </label>
        </div>

        <div className="hoja-y-muestra">
          {formato && (
            <div className="campo">
              <label id="et_posicion">Empezar en la etiqueta {o.posicion}</label>
              <div className="hoja-etiquetas" role="group" aria-labelledby="et_posicion"
                style={{ gridTemplateColumns: `repeat(${formato.columnas}, 1fr)`, aspectRatio: `${formato.columnas * formato.ancho} / ${formato.filas * formato.alto}` }}>
                {Array.from({ length: formato.porHoja }, (_, i) => i + 1).map((n) => (
                  <button key={n} type="button" aria-label={`Empezar en la posición ${n}`} aria-pressed={o.posicion === n}
                    className={n < o.posicion ? "usada" : n === o.posicion ? "primera" : ""} onClick={() => cambiar("posicion", n)} />
                ))}
              </div>
            </div>
          )}
          <div className="campo">
            <label>Primera etiqueta</label>
            {muestra ? (
              <div className="muestra-etiqueta" aria-label="Muestra de la primera etiqueta">
                {muestra.lineas.map((l, i) => (i === 0 ? <strong key={i}>{l}</strong> : <span key={i}>{l}</span>))}
              </div>
            ) : (
              <p className="vacio-ficha">{vista ? "Ninguno tiene dirección." : "Preparando…"}</p>
            )}
          </div>
        </div>

        {error && <p className="aviso error" role="alert">{error}</p>}
        {vista && (
          <p className="resumen-etiquetas" aria-live="polite">
            <strong>{etiquetas(vista.totalEtiquetas)}</strong> en {hojas(vista.hojas)}
            {vista.copias > 1 ? ` (${vista.etiquetas.length} × ${vista.copias} copias)` : ""}
            {vista.direccion === "Envio" ? ` · ${vista.etiquetas.filter((x) => x.deEnvio).length} con dirección de envío` : ""}
          </p>
        )}
        {sinDireccion.length > 0 && (
          <p className="aviso" role="note">
            Sin dirección, no salen: {sinDireccion.slice(0, 5).join(", ")}
            {sinDireccion.length > 5 ? ` y ${sinDireccion.length - 5} más` : ""}.
          </p>
        )}
      </div>
    </Modal>
  );
}
