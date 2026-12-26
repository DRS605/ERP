import { Fragment, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import type { AlbaranCompra } from "../lib/albaranesCompra";
import type { DevolucionCompra, DocumentoDeDevolucion, LineaDevolucionCompra } from "../lib/devolucionesCompra";
import { consultaDe } from "../lib/documentosAlmacen";
import type { FacturaCompraEnLista } from "../lib/facturasCompra";
import { cantidad, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { cuerpoLotes, loteVacio, reglasDe, type FilaLote } from "../lib/lotes";
import { dineroEn } from "../lib/moneda";
import { lineaVacia, useArticulosDeLineas } from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { cantidadCon } from "../lib/unidades";
import { conElSuyo, type MaestrosCompra } from "./CabeceraCompra";
import { EditorLotes } from "./EditorLotes";
import { Enlace } from "./Enlace";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";
import { useCampoSerie } from "./SelectorSerie";

/** Los documentos con los que se ha compensado: las rectificativas del proveedor o los albaranes con los que la ha repuesto. */
export function DocumentosDeCompensacion({ titulo, base, documentos, onDesvincular }: { titulo: string; base: string; documentos: DocumentoDeDevolucion[]; /** Deshace el vínculo con una rectificativa, que sigue registrada. */ onDesvincular?: (d: DocumentoDeDevolucion) => void }) {
  return documentos.length === 0 ? null : (
    <>
      <h3 className="seccion-ficha">{titulo}</h3>
      <table className="tabla-ficha" aria-label={titulo}>
        <thead><tr><th>Número</th><th>Nº del proveedor</th><th>Fecha</th>{onDesvincular && <th></th>}</tr></thead>
        <tbody>
          {documentos.map((d) => (
            <tr key={d.id}>
              <td data-titulo="Número"><Enlace a={`${base}/${d.id}`} className="mono entero">{d.numeroCompleto}</Enlace></td>
              <td data-titulo="Nº del proveedor" className="mono">{d.referencia}</td>
              <td data-titulo="Fecha">{d.fecha && fecha(d.fecha)}</td>
              {onDesvincular && <td className="num"><button type="button" className="enlace" aria-label={`Desvincular ${d.numeroCompleto}`} onClick={() => onDesvincular(d)}>Desvincular</button></td>}
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

/** Las rectificativas del proveedor que ya están registradas: una de ellas abona la devolución. */
export function VincularRectificativa({ devolucion: d, onHecho, onCerrar }: { devolucion: DevolucionCompra; onHecho: (cambiada: DevolucionCompra) => void; onCerrar: () => void }) {
  const [facturas, setFacturas] = useState<FacturaCompraEnLista[] | null>(null);
  const [error, setError] = useState("");
  const [elegida, setElegida] = useState("");
  const { dinero } = dineroEn(d.divisa);
  useEffect(() => {
    let vigente = true;
    api.get<{ facturas: FacturaCompraEnLista[] }>(`/compras/facturas${consultaDe({ proveedorId: d.proveedorId ?? "", texto: d.proveedorId ? "" : d.proveedorTexto, rectificativas: "true" })}`)
      .then((l) => vigente && setFacturas((l?.facturas ?? []).filter((f) => f.situacion !== "Anulada" && !d.abonos.some((a) => a.id === f.id))))
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [d]);
  return (
    <Modal titulo={`Vincular rectificativa a ${d.numeroCompleto}`} ancho={760} textoGuardar="Vincular" onCerrar={onCerrar} onGuardar={!facturas?.length ? undefined : async () => {
      if (!elegida) throw new Error("Selecciona la factura rectificativa.");
      onHecho(await api.post<DevolucionCompra>(`/compras/devoluciones/${d.id}/abonos`, { facturaId: elegida }));
    }}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!facturas && !error && <p>Cargando…</p>}
      {facturas?.length === 0 && <p className="vacio-ficha">El proveedor no tiene otras facturas rectificativas registradas.</p>}
      {!!facturas?.length && (
        <table className="tabla-ficha" aria-label="Rectificativas del proveedor">
          <thead><tr><th></th><th>Número</th><th>Nº del proveedor</th><th>Fecha</th><th className="num">Total</th></tr></thead>
          <tbody>
            {facturas.map((f) => (
              <tr key={f.id}>
                <td><input type="radio" name="dp_abono" aria-label={`Rectificativa ${f.numero}`} checked={elegida === f.id} onChange={() => setElegida(f.id)} /></td>
                <td data-titulo="Número" className="mono">{f.numero}</td>
                <td data-titulo="Nº del proveedor" className="mono">{f.numeroProveedor}</td>
                <td data-titulo="Fecha">{fecha(f.fecha)}</td>
                <td data-titulo="Total" className="num">{f.divisa === d.divisa ? dinero(f.totalDivisa) : dineroEn(f.divisa).dinero(f.totalDivisa)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Modal>
  );
}

/** La mercancía con la que el proveedor repone la devuelta: entra con un albarán sin cargo. */
export function ReponerDevolucionCompra({ devolucion: d, maestros, onHecho, onCerrar }: { devolucion: DevolucionCompra; maestros: MaestrosCompra; onHecho: (albaran: AlbaranCompra) => void; onCerrar: () => void }) {
  const pendientes = useMemo(() => d.lineas.filter((l) => l.porCompensar > 0), [d]);
  const [form, setForm] = useState({ referencia: "", fecha: hoyIso(), almacenId: "", observaciones: "" });
  const [llegan, setLlegan] = useState<Record<string, string>>(() => Object.fromEntries(pendientes.map((l) => [l.id, String(l.porCompensar)])));
  const [lotes, setLotes] = useState<Record<string, FilaLote[]>>(() => Object.fromEntries(pendientes.map((l) => [l.id, [loteVacio()]])));
  const consultadas = useMemo(() => pendientes.map((l) => ({ ...lineaVacia(), clave: l.id, productoId: l.productoId ?? "" })), [pendientes]);
  const articuloDe = useArticulosDeLineas(consultadas);
  const numeracion = useCampoSerie("rp_serie", "AlbaranCompra", { terceroId: d.proveedorId }, true);
  const poner = (cambio: Partial<typeof form>) => setForm((f) => ({ ...f, ...cambio }));

  const reglas = (l: LineaDevolucionCompra) => reglasDe(articuloDe(consultadas.find((x) => x.clave === l.id)!));
  const cuanto = (l: LineaDevolucionCompra) => Number(llegan[l.id]) || 0;
  /** Lo que tienen que sumar sus lotes: los números de serie van por unidad de stock. */
  const entra = (l: LineaDevolucionCompra) => (reglas(l).trazabilidad === "Serie" ? redondear(cuanto(l) * (l.factorUnidad || 1), 3) : cuanto(l));

  async function guardar() {
    const recibidas = pendientes.filter((l) => cuanto(l) > 0);
    if (recibidas.length === 0) throw new Error("Indica la cantidad recibida de alguna línea.");
    const deMas = recibidas.find((l) => cuanto(l) > l.porCompensar);
    if (deMas) throw new Error(`De «${deMas.descripcion}» quedan ${cantidad(deMas.porCompensar)} por reponer.`);
    onHecho(await api.post<AlbaranCompra>(`/compras/devoluciones/${d.id}/reposicion`, {
      fecha: form.fecha || null, referencia: form.referencia.trim() || null, almacenId: form.almacenId || null, observaciones: form.observaciones.trim() || null, serie: numeracion.serie,
      lineas: recibidas.map((l) => ({ lineaId: l.id, cantidad: cuanto(l), lotes: reglas(l).trazabilidad === "Ninguna" ? null : cuerpoLotes(lotes[l.id], entra(l), reglas(l), l.descripcion) })),
    }));
  }

  return (
    <Modal titulo={`Recibir reposición de ${d.numeroCompleto}`} ancho={pendientes.some((l) => reglas(l).trazabilidad !== "Ninguna") ? 940 : 720} textoGuardar="Registrar albarán" onCerrar={onCerrar} onGuardar={guardar}>
      <div className="rejilla">
        <Campo etiqueta="Nº de albarán del proveedor" id="rp_ref"><input id="rp_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
        <Campo etiqueta="Fecha de recepción" id="rp_fecha"><input id="rp_fecha" type="date" min={d.fechaSalida ?? undefined} max={hoyIso()} value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
        {maestros.almacenes.length > 1 && (
          <Campo etiqueta="Almacén" id="rp_almacen"><SelectorMaestro id="rp_almacen" valor={form.almacenId} opciones={conElSuyo(maestros.almacenes, d.almacen?.id, d.almacen?.nombre)} onCambio={(almacenId) => poner({ almacenId })} vacioTexto="Según devolución" /></Campo>
        )}
        <Campo etiqueta="Observaciones" id="rp_obs" ancho={6}><input id="rp_obs" maxLength={1000} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      </div>
      {numeracion.campo}
      <h3 className="seccion-ficha">Mercancía</h3>
      <table className="tabla-ficha tabla-lineas" aria-label="Mercancía por reponer">
        <thead><tr><th>Artículo</th><th className="num">Pendiente</th><th className="num">Recibir</th></tr></thead>
        <tbody>
          {pendientes.map((l) => (
            <Fragment key={l.id}>
              <tr>
                <td data-titulo="Artículo"><div>{l.descripcion}{l.referenciaProveedor && <span className="dato-menor">Ref. proveedor <span className="mono">{l.referenciaProveedor}</span></span>}</div></td>
                <td data-titulo="Pendiente" className="num">{cantidadCon(l.porCompensar, l.unidad)}</td>
                <td data-titulo="Recibir" className="num"><input className="num" type="number" step="any" min={0} max={l.porCompensar} aria-label={`Recibir ${l.descripcion}`} value={llegan[l.id] ?? ""} onChange={(e) => setLlegan((antes) => ({ ...antes, [l.id]: e.target.value }))} /></td>
              </tr>
              {reglas(l).trazabilidad !== "Ninguna" && cuanto(l) > 0 && (
                <tr className="fila-lotes">
                  <td colSpan={3}>
                    <EditorLotes id={`rp_${l.id}`} filas={lotes[l.id]} onCambio={(f) => setLotes((antes) => ({ ...antes, [l.id]: f }))} reglas={reglas(l)} entra={entra(l)} dia={form.fecha || hoyIso()} articulo={l.descripcion} deProveedor />
                  </td>
                </tr>
              )}
            </Fragment>
          ))}
        </tbody>
      </table>
    </Modal>
  );
}
