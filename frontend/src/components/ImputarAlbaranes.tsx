import { useEffect, useMemo, useState } from "react";
import { type ListaAlbaranesCompra } from "../lib/albaranesCompra";
import { REPARTOS_CARGO, type RepartoCargo } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import type { ImputacionEscrita } from "../lib/facturasCompra";
import { eur, fecha } from "../lib/format";
import { hoyIso, masDias } from "../lib/hoy";
import { Campo } from "./Ficha";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

interface Fila { id: string; numero: string; fecha: string; proveedor: string; base: number | null }
interface Props {
  /** La descripción de la línea. */
  linea: string;
  valor: ImputacionEscrita | undefined;
  /** Los albaranes que ya factura la misma factura: son los primeros de la lista. */
  suyos: string[];
  onAceptar: (valor: ImputacionEscrita) => void;
  onCerrar: () => void;
}

/** Los albaranes de compra a cuyo coste de entrada se carga una línea de una factura: el transporte, el arancel, el seguro o la descarga de su mercancía. */
export function ImputarAlbaranes({ linea, valor, suyos, onAceptar, onCerrar }: Props) {
  const [reparto, setReparto] = useState<RepartoCargo>(valor?.reparto ?? "PorImporte");
  const [filtros, setFiltros] = useState({ texto: "", desde: masDias(hoyIso(), -90), hasta: "" });
  const [lista, setLista] = useState<ListaAlbaranesCompra | null>(null);
  const [elegidos, setElegidos] = useState<Map<string, Fila>>(() => new Map((valor?.albaranes ?? []).map((a) => [a.id, { id: a.id, numero: a.numero, fecha: a.fecha, proveedor: "", base: null }])));
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<ListaAlbaranesCompra>(`/compras/albaranes${consultaDe(filtros)}`)
        .then((l) => { if (vigente) { setLista(l); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    }, 250);
    return () => { vigente = false; clearTimeout(espera); };
  }, [filtros]);

  const filas = useMemo(() => {
    const leidos = (lista?.albaranes ?? []).filter((a) => a.estado !== "Anulado").map((a): Fila => ({ id: a.id, numero: a.numeroCompleto, fecha: a.fecha, proveedor: a.proveedorNombre, base: a.base }));
    const vistos = new Set(leidos.map((a) => a.id));
    // Los seleccionados siguen a la vista aunque no cumplan los filtros.
    const primero = (a: Fila) => (elegidos.has(a.id) ? 0 : suyos.includes(a.id) ? 1 : 2);
    return [...[...elegidos.values()].filter((a) => !vistos.has(a.id)), ...leidos].sort((a, b) => primero(a) - primero(b));
    // Al marcar uno no cambia de sitio: el orden es el de cuando se ha leído la lista.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [lista]);

  const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => {
    const ahora = marcarFilas(new Set(antes.keys()), claves, marcado);
    return new Map([...ahora].flatMap((id) => { const suya = filas.find((f) => f.id === id) ?? antes.get(id); return suya ? [[id, suya] as const] : []; }));
  });

  return (
    <Modal titulo="Imputación al coste de entrada" ancho={820} textoGuardar="Aceptar" onCerrar={onCerrar}
      onGuardar={async () => onAceptar({ reparto, albaranes: [...elegidos.values()].map(({ id, numero, fecha: dia }) => ({ id, numero, fecha: dia })) })}>
      <div className="rejilla">
        <Campo etiqueta="Línea" id="ia_linea" ancho={4}><input id="ia_linea" value={linea} readOnly /></Campo>
        <Campo etiqueta="Reparto" id="ia_reparto" ancho={2}>
          <select id="ia_reparto" value={reparto} onChange={(e) => setReparto(e.target.value as RepartoCargo)}>
            {REPARTOS_CARGO.map((r) => <option key={r.valor} value={r.valor}>{r.nombre.replace("Repartido por", "Por")}</option>)}
          </select>
        </Campo>
      </div>
      <div className="acciones-lista filtros-lista">
        <input className="buscador" type="search" aria-label="Buscar albaranes de compra" placeholder="Buscar" value={filtros.texto} onChange={(e) => setFiltros((f) => ({ ...f, texto: e.target.value }))} />
        <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => setFiltros((f) => ({ ...f, desde: e.target.value }))} /></label>
        <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => setFiltros((f) => ({ ...f, hasta: e.target.value }))} /></label>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {filas.length === 0 ? <p className="vacio-ficha">{lista === null && !error ? "Cargando…" : "Sin albaranes de compra."}</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Albaranes de compra">
            <thead><tr><th><MarcaFilas claves={filas.map((f) => f.id)} elegidos={new Set(elegidos.keys())} onMarcar={marcar} etiqueta="Seleccionar todos los albaranes" /></th><th>Albarán</th><th>Fecha</th><th>Proveedor</th><th className="num">Base</th></tr></thead>
            <tbody>
              {filas.map((f) => (
                <tr key={f.id}>
                  <td><MarcaFilas claves={[f.id]} elegidos={new Set(elegidos.keys())} onMarcar={marcar} etiqueta={`Seleccionar ${f.numero}`} /></td>
                  <td data-titulo="Albarán" className="mono">{f.numero}</td>
                  <td data-titulo="Fecha">{fecha(f.fecha)}</td>
                  <td data-titulo="Proveedor">{f.proveedor}</td>
                  <td data-titulo="Base" className="num">{f.base !== null && eur(f.base)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
    </Modal>
  );
}
