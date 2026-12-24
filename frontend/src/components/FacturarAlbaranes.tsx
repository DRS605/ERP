import { useEffect, useMemo, useState } from "react";
import { impedimentoFacturar, numeroDe, pagadorDe, type AlbaranVenta, type LineaAlbaran, type ResumenAlbaran } from "../lib/albaranesVenta";
import { CABECERA_FORZAR_RIESGO } from "../lib/api";
import { api } from "../lib/cliente";
import { AGRUPACIONES_FACTURA, DE_CADA_VEZ, type AgrupacionFactura, type FacturaDeBloque, type FacturaPropuesta, type PropuestaFacturacion } from "../lib/facturacionBloque";
import type { FormaPago } from "../lib/formasPago";
import { loQueSuma } from "../lib/facturas";
import { cantidad, eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { EURO } from "../lib/divisas";
import { dineroEn, enPalabras, esEuro } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { useIr } from "../lib/ruta";
import { hayQueElegirSerie, useSeriesElegibles } from "../lib/series";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";
import { EnSuMoneda } from "./CampoDivisa";
import { PERMISO_FORZAR_RIESGO, type useControlRiesgo } from "./ControlRiesgo";
import { Campo } from "./Ficha";
import { CampoSerie } from "./SelectorSerie";
import { Modal } from "./Modal";

type AFacturar = Pick<ResumenAlbaran, "id" | "numeroCompleto" | "fecha" | "clienteId" | "clienteNombre" | "facturarAId" | "facturarANombre" | "estado" | "basePendiente" | "referencia" | "pedidos" | "formaPagoNombre" | "divisa" | "basePendienteDivisa" | "centroCosteId">;
/** Su total es en euros; lo que suma en su moneda, si es otra, va aparte. */
export interface FacturaHecha { id: string; numeroCompleto: string; total: number; divisa?: string; enDivisa?: { total: number } | null }

interface Props {
  /** Lo que les falta va en su moneda. */
  albaranes: AFacturar[];
  /** El control de riesgo de la pantalla: el aviso sigue a la vista cuando esto se cierra. */
  riesgo: ReturnType<typeof useControlRiesgo>;
  onHechas: (facturas: FacturaHecha[]) => void;
  onCerrar: () => void;
}

/** «Factura F-1 emitida: 10 €.» */
export const facturasEmitidas = (hechas: FacturaHecha[]) => hechas.length === 1 ? `Factura ${hechas[0].numeroCompleto} emitida: ${loQueSuma(hechas[0])}.`
  : `${hechas.length} facturas emitidas, de la ${hechas[0].numeroCompleto} a la ${hechas.slice(-1)[0].numeroCompleto}: ${eur(hechas.reduce((t, f) => t + f.total, 0))}.`;

/** Factura lo que queda de uno o varios albaranes que paga el mismo cliente, o una parte: todo junto o en las facturas que él quiera (una por pedido, por referencia…), que se ven antes de emitirlas. */
export function FacturarAlbaranes({ albaranes, riesgo, onHechas, onCerrar }: Props) {
  const enOrden = useMemo(() => [...albaranes].sort((a, b) => a.fecha.localeCompare(b.fecha) || a.numeroCompleto.localeCompare(b.numeroCompleto)), [albaranes]);
  const [dia, setDia] = useState(hoyIso);
  const [formaPagoId, setFormaPagoId] = useState("");
  const [serie, setSerie] = useState("");
  const [referencia, setReferencia] = useState("");
  const [observaciones, setObservaciones] = useState("");
  const [formas, setFormas] = useState<FormaPago[]>([]);
  const [parte, setParte] = useState(false);
  const [lineas, setLineas] = useState<{ albaran: AlbaranVenta; linea: LineaAlbaran }[] | null>(null);
  const [escrito, setEscrito] = useState<Record<string, string>>({});
  const [agrupacion, setAgrupacion] = useState<AgrupacionFactura>("TodoJunto");
  const [propuesta, setPropuesta] = useState<PropuestaFacturacion | null>(null);
  const [fallo, setFallo] = useState("");
  const [forzar, setForzar] = useState(false);
  const [hechas, setHechas] = useState<FacturaHecha[]>([]);
  const ids = enOrden.map((a) => a.id).join(",");
  const ir = useIr();
  const clienteId = pagadorDe(enOrden[0]);
  // El servidor no deja mezclar monedas en una factura: mientras se eligen las facturas se ven en euros.
  const mezcla = enOrden.some((a) => (a.divisa ?? EURO) !== (enOrden[0].divisa ?? EURO));
  const divisa = mezcla ? EURO : enOrden[0].divisa;
  const falta = (a: AFacturar) => (mezcla ? a.basePendiente : a.basePendienteDivisa ?? a.basePendiente);
  const { dinero, unitario } = dineroEn(divisa);
  const conOtros = enOrden.some((a) => a.facturarAId);
  // Con un solo albarán de un solo pedido no hay nada que repartir.
  const cabenVarias = enOrden.length > 1 || enOrden[0].pedidos.length > 1;
  const repartidas = agrupacion !== "TodoJunto" && !parte;
  // Si no se elige, se cobra como se acordó en el pedido o en el albarán y, si no se dijo nada, como paga el cliente.
  const acordadas = [...new Set(enOrden.map((a) => a.formaPagoNombre ?? ""))];
  const sinElegir = acordadas.length > 1 ? (repartidas ? "La de cada albarán" : "La de los albaranes") : acordadas[0] ? `La acordada: ${acordadas[0]}` : "La del cliente";

  useEffect(() => {
    api.get<FormaPago[]>("/formas-pago?uso=cobros").then((l) => setFormas(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  // Se empieza como dice su ficha.
  useEffect(() => {
    if (!cabenVarias) return;
    let vigente = true;
    api.get<Cliente>(`/clientes/${clienteId}`).then((c) => vigente && c?.agrupacionFactura && setAgrupacion(c.agrupacionFactura)).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [clienteId, cabenVarias]);
  useEffect(() => {
    if (!repartidas) return;
    let vigente = true;
    setPropuesta(null);
    api.post<PropuestaFacturacion>("/albaranes-venta/facturacion/propuesta", { clienteId, albaranIds: ids.split(","), agrupacion, fechaEmision: dia || null, serie: serie || null, formaPagoId: formaPagoId || null }, forzar ? { ...CABECERA_FORZAR_RIESGO } : undefined)
      .then((p) => { if (vigente) { setPropuesta(p); setFallo(""); } })
      .catch((e: Error) => vigente && setFallo(e.message));
    return () => {
      vigente = false;
    };
  }, [repartidas, clienteId, ids, agrupacion, dia, serie, formaPagoId, forzar, hechas]);
  useEffect(() => {
    if (!parte) return;
    let vigente = true;
    void Promise.all(ids.split(",").map((id) => api.get<AlbaranVenta>(`/albaranes-venta/${id}`)))
      .then((l) => vigente && setLineas(l.flatMap((albaran) => albaran.lineas.filter((x) => x.pendienteFacturar > 0).map((linea) => ({ albaran, linea })))))
      .catch(() => vigente && setLineas([]));
    return () => {
      vigente = false;
    };
  }, [parte, ids]);

  // Con albaranes de varios centros la factura no es de ninguno.
  const elegibles = useSeriesElegibles("Factura", { terceroId: clienteId, centroId: enOrden.every((a) => a.centroCosteId === enOrden[0].centroCosteId) ? enOrden[0].centroCosteId : null });
  const ahora = (l: LineaAlbaran) => (l.id in escrito ? numeroDe(escrito[l.id]) ?? 0 : l.pendienteFacturar);
  const baseDe = (l: LineaAlbaran) => redondear(ahora(l) * (l.precioUnitario ?? 0) * (1 - l.porcentajeDescuento / 100));
  const base = parte && lineas ? lineas.reduce((t, x) => t + baseDe(x.linea), 0) : enOrden.reduce((t, a) => t + falta(a), 0);

  // Una factura recapitulativa solo reúne operaciones de un mismo mes natural (art. 13 del Reglamento de facturación).
  const meses = new Set(enOrden.map((a) => a.fecha.slice(0, 7))).size;

  const salen = propuesta?.facturas ?? [];
  const porRiesgo = salen.some((f) => f.codigoImpedimento === "riesgo.superado");

  /** Cada factura va por su cuenta: si alguna no sale, las demás ya están hechas y se vuelve a preparar solo lo que falta. */
  async function facturarRepartidas() {
    const seEmiten = salen.filter((f) => f.peticion !== null);
    if (seEmiten.length === 0) throw new Error(salen[0]?.impedimento ?? "Todavía se están preparando las facturas.");
    const nuevas: FacturaHecha[] = [];
    const errores: string[] = [];
    for (let i = 0; i < seEmiten.length; i += DE_CADA_VEZ) {
      const tanda = seEmiten.slice(i, i + DE_CADA_VEZ);
      const r = await api.post<FacturaDeBloque[]>("/albaranes-venta/facturacion", tanda.map((f) => ({ ...(f.peticion as object), observaciones: observaciones.trim() || null })), forzar ? { ...CABECERA_FORZAR_RIESGO } : undefined)
        .catch((e: Error) => { errores.push(e.message); return [] as FacturaDeBloque[]; });
      r.forEach((x, n) => {
        if (x.facturaId) nuevas.push({ id: x.facturaId, numeroCompleto: x.numeroCompleto ?? "", total: x.total ?? 0 });
        else errores.push(`${tanda[n].detalle ?? "Una"}: ${x.error}`);
      });
      if (errores.length > 0) break;
    }
    const todas = [...hechas, ...nuevas];
    if (errores.length === 0 && seEmiten.length === salen.length) return onHechas(todas);
    setHechas(todas);
    throw new Error([nuevas.length > 0 && facturasEmitidas(nuevas), ...errores, errores.length === 0 && "Las demás no se pueden emitir todavía."].filter(Boolean).join(" "));
  }

  async function facturar() {
    if (repartidas) return facturarRepartidas();
    const no = impedimentoFacturar(enOrden);
    if (no) throw new Error(no);
    const deMas = parte && lineas?.find((x) => ahora(x.linea) > x.linea.pendienteFacturar || ahora(x.linea) < 0);
    if (deMas) throw new Error(`De «${deMas.linea.descripcion}» quedan ${cantidad(deMas.linea.pendienteFacturar)} por facturar en ${deMas.albaran.numeroCompleto}.`);
    const cuerpo = {
      albaranIds: enOrden.map((a) => a.id), fechaEmision: dia || null, formaPagoId: formaPagoId || null, serie: serie || null, referencia: referencia.trim() || null, observaciones: observaciones.trim() || null,
      lineas: parte && lineas ? lineas.filter((x) => ahora(x.linea) > 0).map((x) => ({ lineaAlbaranId: x.linea.id, cantidad: ahora(x.linea) })) : null,
    };
    if (cuerpo.lineas?.length === 0) throw new Error("Indica qué se factura.");
    await riesgo.ejecutar((cabeceras) => api.post<FacturaHecha>("/albaranes-venta/facturar", cuerpo, cabeceras), (f) => onHechas([f]));
  }

  return (
    <Modal titulo={enOrden.length === 1 ? `Facturar ${enOrden[0].numeroCompleto}` : `Facturar ${enOrden.length} albaranes`} textoGuardar={repartidas && salen.length > 1 ? `Emitir ${salen.filter((f) => f.peticion !== null).length} facturas` : "Emitir factura"} ancho={860} onGuardar={facturar}
      onCerrar={() => (hechas.length > 0 ? onHechas(hechas) : onCerrar())}>
      <p><strong>{enOrden[0].facturarANombre ?? enOrden[0].clienteNombre}</strong></p>
      <div className="rejilla">
        <Campo etiqueta="Fecha de la factura" id="fa_fecha" obligatorio><input id="fa_fecha" type="date" value={dia} onChange={(e) => setDia(e.target.value)} /></Campo>
        <Campo etiqueta="Forma de pago" id="fa_forma" ancho={hayQueElegirSerie(elegibles) ? 2 : 4}>
          <select id="fa_forma" value={formaPagoId} onChange={(e) => setFormaPagoId(e.target.value)}>
            <option value="">{sinElegir}</option>
            {formas.filter((f) => f.activo).map((f) => <option key={f.id} value={f.id}>{f.nombre}</option>)}
          </select>
        </Campo>
        <CampoSerie id="fa_serie" elegibles={elegibles} valor={serie} onCambio={setSerie} />
        {cabenVarias && (
          <Campo etiqueta="Facturas" id="fa_como">
            <select id="fa_como" value={parte ? "TodoJunto" : agrupacion} disabled={parte} onChange={(e) => setAgrupacion(e.target.value as AgrupacionFactura)}>
              {AGRUPACIONES_FACTURA.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </Campo>
        )}
        {!repartidas && <Campo etiqueta="Referencia" id="fa_ref"><input id="fa_ref" maxLength={60} value={referencia} onChange={(e) => setReferencia(e.target.value)} /></Campo>}
        <Campo etiqueta="Observaciones" id="fa_obs" ancho={repartidas || !cabenVarias ? 4 : 2}><input id="fa_obs" value={observaciones} onChange={(e) => setObservaciones(e.target.value)} /></Campo>
      </div>
      <p className="nota-campo">{repartidas ? "Cada factura lleva la referencia de su pedido." : "La referencia y las observaciones que no escribas son las de los pedidos y los albaranes."}</p>
      <div className="botones-lineas">
        <label className="casilla"><input type="checkbox" checked={parte} onChange={(e) => setParte(e.target.checked)} />Facturar solo una parte</label>
        {ir && hechas.length === 0 && <button type="button" className="btn small terciario" onClick={() => ir(`/facturas/nuevo?albaran=${ids}`)}>Añadir algo más a la factura</button>}
      </div>
      {!repartidas && !esEuro(divisa) && <p className="aviso" role="note">La factura se hace en {enPalabras(divisa)}, como sus albaranes.</p>}
      {meses > 1 && !repartidas && <p className="aviso" role="note">Hay entregas de {meses} meses distintos. Una factura solo puede reunir las de un mismo mes natural: factura las de cada mes por separado.</p>}
      {repartidas && fallo && <p className="aviso error" role="alert">{fallo}</p>}
      {repartidas && (porRiesgo || forzar) && sesion.tienePermiso(PERMISO_FORZAR_RIESGO) && <label className="casilla"><input type="checkbox" checked={forzar} onChange={(e) => setForzar(e.target.checked)} />Facturar aunque supere su límite de riesgo</label>}
      <div className="tabla-desplazable">
        {repartidas ? <Repartidas propuesta={propuesta} fallo={!!fallo} /> : parte ? lineas === null ? <p className="muted">Cargando…</p> : (
          <table className="tabla-ficha tabla-lineas" aria-label="Lo que se factura">
            <thead><tr><th>Albarán</th><th>Artículo</th><th className="num">Por facturar</th><th className="num">Se factura</th><th className="num">Precio</th><th className="num">Base</th></tr></thead>
            <tbody>
              {lineas.map(({ albaran, linea: l }) => (
                <tr key={l.id}>
                  <td data-titulo="Albarán"><div><span className="mono entero">{albaran.numeroCompleto}</span>{conOtros && <span className="dato-menor">{albaran.clienteNombre}</span>}</div></td>
                  <td data-titulo="Artículo">{l.descripcion}</td>
                  <td data-titulo="Por facturar" className="num">{cantidad(l.pendienteFacturar)}</td>
                  <td data-titulo="Se factura" className="num">
                    <input type="number" step="any" min={0} max={l.pendienteFacturar} className="num" aria-label={`Cuánto se factura de ${l.descripcion} del ${albaran.numeroCompleto}`}
                      value={l.id in escrito ? escrito[l.id] : l.pendienteFacturar} onChange={(e) => setEscrito((x) => ({ ...x, [l.id]: e.target.value }))} />
                  </td>
                  <td data-titulo="Precio" className="num">{unitario(l.precioUnitario, 6)}{l.porcentajeDescuento > 0 && <span className="dato-menor">−{cantidad(l.porcentajeDescuento)} %</span>}</td>
                  <td data-titulo="Base" className="num">{dinero(baseDe(l))}</td>
                </tr>
              ))}
              <tr className="fila-total"><td colSpan={5}>Base imponible</td><td className="num">{dinero(base)}</td></tr>
            </tbody>
          </table>
        ) : (
          <table className="tabla-ficha" aria-label="Albaranes que se facturan">
            <thead><tr><th>Albarán</th><th>Fecha</th>{conOtros && <th>Entregado a</th>}<th>Referencia</th><th className="num">Por facturar</th></tr></thead>
            <tbody>
              {enOrden.map((a) => (
                <tr key={a.id}><td data-titulo="Albarán" className="mono">{a.numeroCompleto}</td><td data-titulo="Fecha">{fecha(a.fecha)}</td>{conOtros && <td data-titulo="Entregado a">{a.clienteNombre}</td>}<td data-titulo="Referencia">{a.referencia}</td><td data-titulo="Por facturar" className="num">{dinero(falta(a))}</td></tr>
              ))}
              <tr className="fila-total"><td colSpan={conOtros ? 4 : 3}>Base imponible</td><td className="num">{dinero(base)}</td></tr>
            </tbody>
          </table>
        )}
      </div>
    </Modal>
  );
}

/** Las facturas que saldrán, con lo que distingue a cada una. */
function Repartidas({ propuesta, fallo }: { propuesta: PropuestaFacturacion | null; fallo: boolean }) {
  if (!propuesta) return fallo ? null : <p className="muted" role="status">Preparando las facturas…</p>;
  const total = propuesta.facturas.reduce((t, f) => t + (f.factura?.total ?? 0), 0);
  const notas = (f: FacturaPropuesta) => [f.impedimento, ...f.avisos].filter(Boolean);
  return (
    <>
      <table className="tabla-ficha" aria-label="Facturas que saldrán">
        <thead><tr><th>Factura</th><th>Albaranes</th><th className="num">Base</th><th className="num">Total</th></tr></thead>
        <tbody>
          {propuesta.facturas.map((f) => (
            <tr key={f.clave}>
              <td data-titulo="Factura"><div>{f.detalle ?? fecha(f.periodoHasta)}{notas(f).map((n) => <span key={n} className="dato-menor mal">{n}</span>)}</div></td>
              <td data-titulo="Albaranes" className="mono">{f.albaranes.map((a) => a.numeroCompleto).join(", ")}</td>
              <td data-titulo="Base" className="num">{eur(f.albaranes.reduce((t, a) => t + a.base, 0))}</td>
              <td data-titulo="Total" className="num"><div>{f.factura && <>{eur(f.factura.total)}<EnSuMoneda divisa={f.factura.divisa} importe={f.factura.totalDivisa} /></>}</div></td>
            </tr>
          ))}
          <tr className="fila-total"><td colSpan={3}>{propuesta.facturas.length === 1 ? "Una factura" : `${propuesta.facturas.length} facturas`}</td><td className="num">{eur(total)}</td></tr>
        </tbody>
      </table>
      {propuesta.fuera.map((a) => <p key={a.id} className="aviso" role="note">{a.numeroCompleto} no entra: {a.motivo.charAt(0).toLowerCase()}{a.motivo.slice(1)}</p>)}
    </>
  );
}
