import { useEffect, useMemo, useState } from "react";
import { Enlace } from "../components/Enlace";
import { SelectorMaestro } from "../components/Ficha";
import type { DestinoCargo } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { hoyIso, inicioDeMes } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

type Situacion = "Todo" | "Facturado" | "SinFacturar" | "Compras";
const SITUACIONES: { valor: Situacion; nombre: string }[] = [
  { valor: "Todo", nombre: "Todo" }, { valor: "Facturado", nombre: "Ventas facturadas" }, { valor: "SinFacturar", nombre: "Ventas sin facturar" }, { valor: "Compras", nombre: "Compras recibidas" },
];
type Origen = "Factura" | "Albaran" | "Recepcion";
/** De qué documento es: cómo se llama, dónde está su ficha y la de su cliente o proveedor. Una recepción se ve en su pedido. */
const ORIGENES: Record<Origen, { nombre: string; ruta: string; tercero: string }> = {
  Factura: { nombre: "", ruta: "/facturas", tercero: "/clientes" }, Albaran: { nombre: "Albarán ", ruta: "/albaranes", tercero: "/clientes" }, Recepcion: { nombre: "Recepción ", ruta: "/pedidos-compra", tercero: "/proveedores" },
};
/** Cómo se le ha cobrado al cliente. */
const AL_CLIENTE: Record<DestinoCargo, string> = { Aparte: "Aparte", EnElPrecio: "En el precio", SoloCoste: "Sin repercutir", Suplido: "Suplido" };

interface Cargo {
  origen: Origen;
  concepto: string;
  destino: DestinoCargo;
  documentoId: string;
  documento: string;
  fecha: string;
  terceroId: string | null;
  tercero: string;
  importe: number;
}
interface Acreedor { acreedorId: string; acreedor: string; total: number; cargos: Cargo[] }
/** GET /informes/cargos-acreedor */
interface Informe { desde: string; hasta: string; total: number; acreedores: Acreedor[] }
interface Proveedor { id: string; nombre: string; codigo?: string | null; activo?: boolean }

/** Lo que hay que pagar a transportistas, aseguradoras, agentes… por los conceptos adicionales de las ventas y de las compras. */
export function CargosAcreedor() {
  const toast = useToast();
  const [desde, setDesde] = useState(inicioDeMes(hoyIso()));
  const [hasta, setHasta] = useState(hoyIso());
  const [acreedor, setAcreedor] = useState("");
  const [situacion, setSituacion] = useState<Situacion>("Todo");
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [informe, setInforme] = useState<Informe | null>(null);
  const [error, setError] = useState("");
  const consulta = consultaDe({ desde, hasta, acreedor, situacion });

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
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!informe && !error && <p className="muted">Cargando…</p>}
      {acreedores.length > 0 && <p className="nota-informe">Importes sin IVA. Las rectificativas restan.</p>}
      {informe && (
        <section className="tarjeta-lista tarjeta-seccion">
          {acreedores.length === 0 ? <p className="vacio-ficha">Sin conceptos con acreedor en esas fechas.</p> : (
            <div className="tabla-desplazable">
              <table className="tabla-ficha tabla-riesgo" aria-label="Conceptos por acreedor">
                <thead><tr><th>Fecha</th><th>Documento</th><th>Cliente o proveedor</th><th>Concepto</th><th>Repercusión</th><th className="num">Importe</th></tr></thead>
                {acreedores.map((a) => (
                  <tbody key={a.acreedorId} aria-label={a.acreedor}>
                    <tr className="fila-grupo"><th colSpan={6} scope="rowgroup"><Enlace a={`/proveedores/${a.acreedorId}`}>{a.acreedor}</Enlace> <span className="cuenta-grupo">{a.cargos.length === 1 ? "1 concepto" : `${a.cargos.length} conceptos`}</span></th></tr>
                    {a.cargos.map((c, i) => (
                      <tr key={`${c.documentoId}|${i}`}>
                        <td data-titulo="Fecha">{fecha(c.fecha)}</td>
                        <td data-titulo="Documento"><Enlace a={`${ORIGENES[c.origen].ruta}/${c.documentoId}`} className="mono">{ORIGENES[c.origen].nombre}{c.documento}</Enlace>{c.origen === "Albaran" && <span className="detalle-cliente">Sin facturar</span>}</td>
                        <td data-titulo="Cliente o proveedor">{c.terceroId ? <Enlace a={`${ORIGENES[c.origen].tercero}/${c.terceroId}`}>{c.tercero}</Enlace> : c.tercero}</td>
                        <td data-titulo="Concepto">{c.concepto}</td>
                        <td data-titulo="Repercusión">{c.origen === "Recepcion" ? "Coste de la compra" : AL_CLIENTE[c.destino]}</td>
                        <td data-titulo="Importe" className="num">{eur(c.importe)}</td>
                      </tr>
                    ))}
                    <tr className="fila-subtotal"><td colSpan={5}>Total de {a.acreedor}</td><td className="num">{eur(a.total)}</td></tr>
                  </tbody>
                ))}
                {acreedores.length > 1 && <tfoot><tr className="fila-subtotal"><td colSpan={5}>Total</td><td className="num">{eur(informe.total)}</td></tr></tfoot>}
              </table>
            </div>
          )}
        </section>
      )}
    </div>
  );
}
