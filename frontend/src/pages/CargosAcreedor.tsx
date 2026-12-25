import { useEffect, useMemo, useState } from "react";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { SelectorMaestro } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { api } from "../lib/cliente";
import { apartarConceptos, claveConcepto, cuantosConceptos, ORIGENES, paraLiquidar, repercusion, type ConceptoDeAcreedor } from "../lib/conceptosAcreedor";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { hoyIso, inicioDeMes } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { redondear } from "../lib/redondeo";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

type Situacion = "Todo" | "Facturado" | "SinFacturar" | "Compras";
const SITUACIONES: { valor: Situacion; nombre: string }[] = [
  { valor: "Todo", nombre: "Todo" }, { valor: "Facturado", nombre: "Ventas facturadas" }, { valor: "SinFacturar", nombre: "Ventas sin facturar" }, { valor: "Compras", nombre: "Compras recibidas" },
];
type Liquidacion = "Todos" | "Pendientes" | "Liquidados";
const LIQUIDACIONES: { valor: Liquidacion; nombre: string }[] = [{ valor: "Todos", nombre: "Todos" }, { valor: "Pendientes", nombre: "Pendientes" }, { valor: "Liquidados", nombre: "Liquidados" }];

type Cargo = ConceptoDeAcreedor & { terceroId: string | null };
interface Acreedor { acreedorId: string; acreedor: string; total: number; pendiente: number; cargos: Cargo[] }
/** GET /informes/cargos-acreedor */
interface Informe { desde: string; hasta: string; total: number; pendiente: number; acreedores: Acreedor[] }
interface Proveedor { id: string; nombre: string; codigo?: string | null; activo?: boolean }

/** Lo que hay que pagar a transportistas, aseguradoras, agentes… por los conceptos adicionales de las ventas y de las compras, y las facturas suyas que lo pagan. */
export function CargosAcreedor() {
  const toast = useToast();
  const ir = useIr();
  const [desde, setDesde] = useState(inicioDeMes(hoyIso()));
  const [hasta, setHasta] = useState(hoyIso());
  const [acreedor, setAcreedor] = useState("");
  const [situacion, setSituacion] = useState<Situacion>("Todo");
  const [liquidacion, setLiquidacion] = useState<Liquidacion>("Todos");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [agrupar, setAgrupar] = useState(false);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [informe, setInforme] = useState<Informe | null>(null);
  const [error, setError] = useState("");
  const consulta = consultaDe({ desde, hasta, acreedor, situacion, liquidacion });

  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then((l) => setProveedores(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  useEffect(() => {
    let vigente = true;
    api.get<Informe>(`/informes/cargos-acreedor${consulta}`).then((r) => { if (vigente) { setInforme(r); setError(""); } })
      .catch((e: Error) => { if (vigente) { setInforme(null); setError(e.message); } });
    return () => { vigente = false; };
  }, [consulta]);
  const descargar = (formato: "pdf" | "csv") =>
    descargarListado(`/informes/cargos-acreedor/${formato}${consulta}`, `cargos-acreedor-${desde.replace(/-/g, "")}-${hasta.replace(/-/g, "")}.${formato}`).catch((e: Error) => toast(e.message, "err"));

  const acreedores = informe?.acreedores ?? [];
  // Se puede elegir a uno que ya esté de baja si tiene algo entre esos días.
  const opciones = useMemo(() => [...proveedores, ...(informe?.acreedores ?? []).filter((a) => !proveedores.some((p) => p.id === a.acreedorId)).map((a) => ({ id: a.acreedorId, nombre: a.acreedor, activo: true }))], [proveedores, informe]);
  const factura = !!ir && sesion.tienePermiso("gasto.gestionar");
  const clave = (a: Acreedor, c: Cargo) => `${a.acreedorId}|${claveConcepto(c)}`;
  const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));
  // Solo lo que se ve: al cambiar de filtro lo demás deja de contar.
  const marcados = acreedores.map((a) => ({ a, suyos: a.cargos.filter((c) => c.pendiente !== 0 && elegidos.has(clave(a, c))) })).filter((x) => x.suyos.length > 0);
  const cuantos = marcados.reduce((t, x) => t + x.suyos.length, 0);
  const columnas = factura ? 7 : 6;
  return (
    <div>
      <div className="cabecera-lista">
        <h1>Conceptos por acreedor</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" disabled={!acreedores.length} onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" disabled={!acreedores.length} onClick={() => void descargar("pdf")}>Imprimir</button>
        </div>
      </div>
      <div className="acciones-lista filtros-lista">
        <label className="entre-fechas">Desde <input type="date" value={desde} onChange={(e) => setDesde(e.target.value)} /></label>
        <label className="entre-fechas">Hasta <input type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></label>
        <label className="entre-fechas" htmlFor="ca_acreedor">Acreedor <SelectorMaestro id="ca_acreedor" valor={acreedor} opciones={opciones} vacioTexto="Todos" onCambio={setAcreedor} /></label>
        <div className="segmentado" role="group" aria-label="Documentos">
          {SITUACIONES.map((s) => <button key={s.valor} type="button" className={situacion === s.valor ? "activo" : ""} aria-pressed={situacion === s.valor} onClick={() => setSituacion(s.valor)}>{s.nombre}</button>)}
        </div>
        <div className="segmentado" role="group" aria-label="Liquidación">
          {LIQUIDACIONES.map((l) => <button key={l.valor} type="button" className={liquidacion === l.valor ? "activo" : ""} aria-pressed={liquidacion === l.valor} onClick={() => setLiquidacion(l.valor)}>{l.nombre}</button>)}
        </div>
      </div>
      {cuantos > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con los conceptos seleccionados">
          <strong>{cuantos} {cuantos === 1 ? "seleccionado" : "seleccionados"} · {eur(redondear(marcados.flatMap((x) => x.suyos).reduce((t, c) => t + c.pendiente, 0)))}</strong>
          {marcados.length === 1 ? (
            <>
              <button type="button" className="btn small secondary"
                onClick={() => ir!(`/facturas-compra/nuevo?conceptos=${apartarConceptos({ proveedorId: marcados[0].a.acreedorId, conceptos: marcados[0].suyos.map(paraLiquidar), agrupar })}`)}>Registrar factura</button>
              <label className="casilla"><input type="checkbox" checked={agrupar} onChange={(e) => setAgrupar(e.target.checked)} /> Agrupar por concepto</label>
            </>
          ) : <span>Una factura solo admite conceptos de un acreedor.</span>}
          <button type="button" className="btn small ghost" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
        </div>
      )}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!informe && !error && <p className="muted">Cargando…</p>}
      {acreedores.length > 0 && <p className="nota-informe">Importes sin IVA.</p>}
      {informe && (
        <section className="tarjeta-lista tarjeta-seccion">
          {acreedores.length === 0 ? <p className="vacio-ficha">Sin conceptos con acreedor en esas fechas.</p> : (
            <div className="tabla-desplazable">
              <table className="tabla-ficha tabla-riesgo" aria-label="Conceptos por acreedor">
                <thead><tr>{factura && <th aria-label="Seleccionar" />}<th>Fecha</th><th>Documento</th><th>Cliente o proveedor</th><th>Concepto</th><th>Repercusión</th><th>Factura</th><th className="num">Importe</th><th className="num">Pendiente</th></tr></thead>
                {acreedores.map((a) => (
                  <tbody key={a.acreedorId} aria-label={a.acreedor}>
                    <tr className="fila-grupo"><th colSpan={columnas + 2} scope="rowgroup">{factura && a.pendiente !== 0 && <MarcaFilas claves={a.cargos.filter((c) => c.pendiente !== 0).map((c) => clave(a, c))} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar lo pendiente de ${a.acreedor}`} />}<Enlace a={`/proveedores/${a.acreedorId}`}>{a.acreedor}</Enlace> <span className="cuenta-grupo">{cuantosConceptos(a.cargos.length)}</span></th></tr>
                    {a.cargos.map((c, i) => (
                      <tr key={`${c.documentoId}|${i}`}>
                        {factura && <td>{c.pendiente !== 0 && <MarcaFilas claves={[clave(a, c)]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${c.concepto} de ${c.documento}`} />}</td>}
                        <td data-titulo="Fecha">{fecha(c.fecha)}</td>
                        <td data-titulo="Documento"><div><Enlace a={`${ORIGENES[c.origen].ruta}/${c.documentoId}`} className="mono">{ORIGENES[c.origen].nombre}{c.documento}</Enlace>{c.origen === "Albaran" && <span className="detalle-cliente">Sin facturar</span>}</div></td>
                        <td data-titulo="Cliente o proveedor">{c.terceroId ? <Enlace a={`${ORIGENES[c.origen].tercero}/${c.terceroId}`}>{c.tercero}</Enlace> : c.tercero}</td>
                        <td data-titulo="Concepto">{c.concepto}</td>
                        <td data-titulo="Repercusión">{repercusion(c)}</td>
                        <td data-titulo="Factura"><DocumentosEnlazados base="/facturas-compra" documentos={c.facturas} /></td>
                        <td data-titulo="Importe" className="num">{eur(c.importe)}</td>
                        <td data-titulo="Pendiente" className="num">{c.pendiente !== 0 && <strong>{eur(c.pendiente)}</strong>}</td>
                      </tr>
                    ))}
                    <tr className="fila-subtotal"><td colSpan={columnas}>Total de {a.acreedor}</td><td data-titulo="Importe" className="num">{eur(a.total)}</td><td data-titulo="Pendiente" className="num">{eur(a.pendiente)}</td></tr>
                  </tbody>
                ))}
                {acreedores.length > 1 && <tfoot><tr className="fila-subtotal"><td colSpan={columnas}>Total</td><td data-titulo="Importe" className="num">{eur(informe.total)}</td><td data-titulo="Pendiente" className="num">{eur(informe.pendiente)}</td></tr></tfoot>}
              </table>
            </div>
          )}
        </section>
      )}
    </div>
  );
}
