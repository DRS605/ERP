import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { situacionDeFacturaCompra, type FacturaCompra, type FacturaCompraAbierta, type FacturaCompraEnLista, type ListaFacturasCompra } from "../lib/facturasCompra";
import { fecha } from "../lib/format";
import { dineroEn, enPalabras } from "../lib/moneda";
import {
  admitePeriodo, CAUSAS_RECTIFICACION_COMPRA, causaDeCompra, CLAVES_RECTIFICACION_COMPRA, conCausa, METODOS_RECTIFICACION_COMPRA, rectificadaSinRegistrar, type CausaRectificacionCompra, type ClaveRectificacionCompra,
  type MetodoRectificacionCompra, type RectificacionEscrita, type RectificadaEscrita,
} from "../lib/rectificativasCompra";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

interface Props {
  rectifica: RectificacionEscrita;
  onCambio: (rectifica: RectificacionEscrita) => void;
  /** De quién son las facturas. Sin ficha, se buscan por su nombre. */
  proveedor: { id: string | null; nombre: string };
  /** Ya hay líneas: otra causa no cambia el método. */
  conLineas: boolean;
  /** Solo cambia por qué se rectifica, no cómo ni qué facturas. */
  fijo?: boolean;
  onElegidas: (facturas: FacturaCompra[]) => void;
}

/** Por qué rectifica el proveedor, cómo lo hace y qué facturas. */
export function CamposRectificacion({ rectifica: r, onCambio, proveedor, conLineas, fijo, onElegidas }: Props) {
  const [eligiendo, setEligiendo] = useState(false);
  const poner = (cambio: Partial<RectificacionEscrita>) => onCambio({ ...r, ...cambio });
  const ponerFactura = (clave: string, cambio: Partial<RectificadaEscrita>) => poner({ facturas: r.facturas.map((f) => (f.clave === clave ? { ...f, ...cambio } : f)) });
  const suClave = causaDeCompra(r.causa)?.clave;
  return (
    <>
      <h3 className="seccion-ficha">Rectificación</h3>
      <div className="rejilla">
        <Campo etiqueta="Causa" id="fcp_causa" ancho={3}>
          <select id="fcp_causa" value={r.causa} onChange={(e) => onCambio(conCausa(r, e.target.value as CausaRectificacionCompra | "", conLineas || !!fijo))}>
            <option value="">Seleccionar</option>
            {CAUSAS_RECTIFICACION_COMPRA.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Método" id="fcp_metodo" ancho={3}>
          <select id="fcp_metodo" value={r.metodo} disabled={fijo} onChange={(e) => poner({ metodo: e.target.value as MetodoRectificacionCompra })}>
            {METODOS_RECTIFICACION_COMPRA.map((m) => <option key={m.valor} value={m.valor} disabled={m.valor === "Sustitucion" && r.facturas.some((f) => !f.facturaId)}>{m.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Clave de declaración" id="fcp_claverect" ancho={3}>
          <select id="fcp_claverect" value={r.clave} onChange={(e) => poner({ clave: e.target.value as ClaveRectificacionCompra | "" })}>
            <option value="">Según causa{suClave ? ` · ${suClave}` : ""}</option>
            {CLAVES_RECTIFICACION_COMPRA.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Motivo" id="fcp_motivo" ancho={3}><input id="fcp_motivo" maxLength={300} value={r.explicacion} onChange={(e) => poner({ explicacion: e.target.value })} /></Campo>
        {admitePeriodo(r) && (
          <>
            <Campo etiqueta="Periodo del descuento, desde" id="fcp_desde" ancho={3}><input id="fcp_desde" type="date" value={r.desde} onChange={(e) => poner({ desde: e.target.value })} /></Campo>
            <Campo etiqueta="Hasta" id="fcp_hasta" ancho={3}><input id="fcp_hasta" type="date" value={r.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></Campo>
          </>
        )}
      </div>
      {r.facturas.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-vencimientos" aria-label="Facturas rectificadas">
            <thead><tr><th>Factura rectificada</th><th>Fecha</th><th>Registro</th><th className="num">Total</th>{!fijo && <th aria-label="Acciones" />}</tr></thead>
            <tbody>
              {r.facturas.map((f, i) => (
                <tr key={f.clave}>
                  <td data-titulo="Factura rectificada">
                    {f.facturaId ? <Enlace a={`/facturas-compra/${f.facturaId}`} className="mono entero">{f.numero}</Enlace>
                      : <input aria-label={`Número de la factura rectificada ${i + 1}`} maxLength={60} disabled={fijo} value={f.numero} onChange={(e) => ponerFactura(f.clave, { numero: e.target.value })} />}
                  </td>
                  <td data-titulo="Fecha">{f.facturaId ? fecha(f.fecha) : <input type="date" aria-label={`Fecha de la factura rectificada ${i + 1}`} disabled={fijo} value={f.fecha} onChange={(e) => ponerFactura(f.clave, { fecha: e.target.value })} />}</td>
                  <td data-titulo="Registro" className="mono">{f.registro ?? "Sin registrar"}</td>
                  <td data-titulo="Total" className="num">{f.total !== undefined && dineroEn(f.divisa).dinero(f.total)}</td>
                  {!fijo && <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar la factura ${f.numero || i + 1}`} onClick={() => poner({ facturas: r.facturas.filter((x) => x.clave !== f.clave) })}>Quitar</button></td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {!fijo && (
        <div className="acciones-saldo">
          <button type="button" className="btn small secondary" onClick={() => setEligiendo(true)}>Seleccionar facturas</button>
          {r.metodo === "Diferencias" && <button type="button" className="btn small terciario" onClick={() => poner({ facturas: [...r.facturas, rectificadaSinRegistrar()] })}>Factura sin registrar</button>}
        </div>
      )}
      {eligiendo && <SeleccionarFacturas proveedor={proveedor} puestas={r.facturas} onCerrar={() => setEligiendo(false)} onElegidas={(facturas) => { setEligiendo(false); onElegidas(facturas); }} />}
    </>
  );
}

const A_LA_VISTA = 50;

/** Las facturas del proveedor que se pueden rectificar. */
function SeleccionarFacturas({ proveedor, puestas, onElegidas, onCerrar }: { proveedor: Props["proveedor"]; puestas: RectificadaEscrita[]; onElegidas: Props["onElegidas"]; onCerrar: () => void }) {
  const [texto, setTexto] = useState("");
  const [facturas, setFacturas] = useState<FacturaCompraEnLista[] | null>(null);
  const [error, setError] = useState("");
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  useEffect(() => {
    let vigente = true;
    const consulta = consultaDe(proveedor.id ? { proveedorId: proveedor.id, texto } : { texto: texto || proveedor.nombre });
    const espera = setTimeout(() => {
      api.get<ListaFacturasCompra>(`/compras/facturas${consulta}`)
        .then((l) => vigente && setFacturas((l?.facturas ?? []).filter((f) => f.situacion !== "Anulada" && f.situacion !== "PendienteAprobacion" && (proveedor.id || !f.proveedorId)))).catch((e: Error) => vigente && setError(e.message));
    }, texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [proveedor.id, proveedor.nombre, texto]);

  const suDivisa = puestas.find((f) => f.facturaId)?.divisa ?? facturas?.find((f) => elegidas.has(f.id))?.divisa;
  const libres = (facturas ?? []).filter((f) => !puestas.some((x) => x.facturaId === f.id));
  const vistas = libres.slice(0, A_LA_VISTA);
  async function elegir() {
    if (elegidas.size === 0) throw new Error("Selecciona la factura rectificada.");
    onElegidas(await Promise.all([...elegidas].map((id) => api.get<FacturaCompraAbierta>(`/compras/facturas/${id}`).then((a) => a.factura))));
  }
  return (
    <Modal titulo="Facturas rectificadas" ancho={820} textoGuardar="Añadir" onCerrar={onCerrar} onGuardar={elegir}>
      <input className="buscador" type="search" aria-label="Buscar facturas" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!facturas ? !error && <p>Cargando…</p> : vistas.length === 0 ? <p className="vacio-ficha">{facturas.length > 0 ? "Sin más facturas de" : "Sin facturas de"} {proveedor.nombre}.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Facturas del proveedor">
            <thead><tr><th aria-label="Seleccionar" /><th>Factura</th><th>Fecha</th><th>Registro</th><th>Concepto</th><th>Situación</th><th className="num">Total</th></tr></thead>
            <tbody>
              {vistas.map((f) => {
                const nombre = f.numeroProveedor ?? f.numero;
                const situacion = situacionDeFacturaCompra(f);
                const otra = suDivisa !== undefined && enPalabras(suDivisa) !== enPalabras(f.divisa);
                return (
                  <tr key={f.id}>
                    <td>{!otra && <MarcaFilas claves={[f.id]} elegidos={elegidas} onMarcar={(claves, marcado) => setElegidas((antes) => marcarFilas(antes, claves, marcado))} etiqueta={`Seleccionar ${nombre}`} />}</td>
                    <td data-titulo="Factura"><div><span className="mono entero">{nombre}</span>{f.rectificativa && <span className="dato-menor">Rectificativa</span>}</div></td>
                    <td data-titulo="Fecha">{fecha(f.fechaFactura)}</td><td data-titulo="Registro" className="mono">{f.numero}</td><td data-titulo="Concepto"><span className="una-linea" title={f.concepto}>{f.concepto}</span></td>
                    <td data-titulo="Situación"><span className={`pill ${situacion.clase}`}>{situacion.nombre}</span></td><td data-titulo="Total" className="num">{dineroEn(f.divisa).dinero(f.totalDivisa)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {libres.length > vistas.length && <p className="aviso" role="note">Demasiados resultados. Afina la búsqueda.</p>}
    </Modal>
  );
}
