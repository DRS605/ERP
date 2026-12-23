import { useTituloPestana } from "../components/PestanasTrabajo";
import { Enlace } from "../components/Enlace";
import { RutaFicha, useIr } from "../lib/ruta";
import { consultaDocumentos } from "../lib/cartasPorte";
import { Fragment, useCallback, useEffect, useMemo, useState } from "react";
import { DescripcionLinea, type KitDeLinea } from "../components/DescripcionLinea";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { descargarListado } from "../lib/listadoTerceros";
import { eur, fecha, cantidad, eurPrecio, trimestre } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Modal } from "../components/Modal";
import { TrazaDocumento } from "../components/TrazaDocumento";
import type { Actividad, Cliente, FacturaResumen } from "../lib/tipos";
import { EditorLineasVenta, TotalDocumento, codigoIvaEfectivo, conIvaGeneral, cuerpoLinea, lineaNueva, lineasPorCalcular, lineasUtiles, type LineaVenta, type ProductoOpcion } from "../components/EditorLineasVenta";
import { SelectorIva } from "../components/SelectorIva";
import { etiquetaCorta, impuestosDeVenta, nombreImpuesto, useImpuestos, type Impuesto } from "../lib/impuestos";
import { cuotaPlastico, kgRepercutidos, type PlasticoDeLinea } from "../lib/plastico";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import { useCargosDocumento } from "../lib/cargosVenta";
import { useCentrosCoste, type ImporteCentro } from "../lib/centrosCoste";
import { CentrosDocumento, SelectorCentroCoste } from "../components/CentroCoste";

interface LineaDetalle {
  productoId?: string | null;
  codigoIva: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  porcentajeIva: number;
  base: number;
  kit?: KitDeLinea | null; referenciaCliente?: string | null;
  plastico?: PlasticoDeLinea[] | null;
  /** La línea del impuesto de los envases de plástico, que pone el servidor. */
  esImpuestoPlastico?: boolean;
  /** Con qué albarán se entregó, de qué pedido y con qué número lo pidió el cliente. */
  albaranId?: string | null; albaranNumero?: string | null; albaranFecha?: string | null;
  pedidoId?: string | null; pedidoNumero?: string | null; suReferencia?: string | null;
}
interface FacturaDetalle extends FacturaResumen {
  fechaOperacion: string;
  fechaDevengo?: string | null;
  clienteCalle: string;
  clienteCodigoPostal: string;
  clientePoblacion: string;
  clienteProvincia: string;
  clientePais: string;
  porcentajeIrpf: number;
  recargoTotal: number;
  lineas: LineaDetalle[];
  mencionFiscal?: string | null;
  mencionPlastico?: string | null;
  motivoRectificacion?: string | null;
  motivoAnulacion?: string | null;
  rectificaNumero?: string | null;
  rectificaFecha?: string | null;
  centrosCoste?: ImporteCentro[] | null;
}

/** Domicilio del destinatario en líneas (calle; CP población (provincia); país si no es España). */
function domicilioDestinatario(f: Pick<FacturaDetalle, "clienteCalle" | "clienteCodigoPostal" | "clientePoblacion" | "clienteProvincia" | "clientePais">): string[] {
  const lineas: string[] = [];
  if (f.clienteCalle?.trim()) lineas.push(f.clienteCalle.trim());
  let localidad = [f.clienteCodigoPostal, f.clientePoblacion].filter((x) => x && x.trim()).map((x) => x.trim()).join(" ");
  const provincia = f.clienteProvincia?.trim();
  if (provincia && provincia.toLowerCase() !== (f.clientePoblacion ?? "").trim().toLowerCase()) {
    localidad = localidad ? `${localidad} (${provincia})` : provincia;
  }
  if (localidad) lineas.push(localidad);
  const pais = f.clientePais?.trim();
  if (pais && !["ES", "ESP", "ESPAÑA", "ESPANA"].includes(pais.toUpperCase())) lineas.push(pais.toUpperCase());
  return lineas;
}
interface LineaRect {
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  descuento: number;
  codigoIva: string;
  /** Kilos de plástico por los que se le añade el impuesto en cada unidad, si la factura lo lleva aparte. */
  kgPlastico: number;
}
interface Rectificacion { factura: FacturaDetalle; motivo: string; lineas: LineaRect[]; }
interface MovimientoSaldo { id: string; sentido: string; importe: number; fecha: string; metodo: string | null; }
interface Saldo { total: number; liquidado: number; pendiente: number; estado: string; movimientos: MovimientoSaldo[]; }
interface Comercial { id: string; nombre: string; }
interface FormaPago { id: string; nombre: string; }

/** Dos líneas salen del mismo albarán y del mismo pedido. */
const mismoOrigen = (a: LineaDetalle, b?: LineaDetalle) => !!b && a.albaranId === b.albaranId && a.pedidoId === b.pedidoId && a.suReferencia === b.suReferencia;
/** «PV-1, PV-2 y 3 más» */
const unosCuantos = (numeros: string[] = []) => (numeros.length <= 3 ? numeros.join(", ") : `${numeros.slice(0, 2).join(", ")} y ${numeros.length - 2} más`);

function estadoPill(estado: string) {
  const tipo = estado === "Emitida" ? "ok" : estado === "Anulada" ? "err" : "warn";
  return <span className={`pill ${tipo}`}>{estado}</span>;
}

export function Facturas() {
  const toast = useToast();
  const ir = useIr();
  const riesgo = useControlRiesgo();
  const [facturas, setFacturas] = useState<FacturaResumen[] | null>(null);
  const [error, setError] = useState("");
  const [detalle, setDetalle] = useState<FacturaDetalle | null>(null);
  const [saldo, setSaldo] = useState<Saldo | null>(null);
  const [anulando, setAnulando] = useState(false);
  const [motivoAnular, setMotivoAnular] = useState("");
  const [rect, setRect] = useState<Rectificacion | null>(null);

  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  // Se imprimen de la más antigua a la más nueva, al revés que en la lista.
  const juntas = (facturas ?? []).filter((f) => elegidas.has(f.id)).reverse();
  const marcar = (claves: string[], si: boolean) => setElegidas((antes) => marcarFilas(antes, claves, si));

  const [creando, setCreando] = useState(false);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [actividades, setActividades] = useState<Actividad[]>([]);
  const [productos, setProductos] = useState<ProductoOpcion[]>([]);
  const { impuestos, general } = useImpuestos(creando || rect !== null);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const [comerciales, setComerciales] = useState<Comercial[]>([]);
  const [formasPago, setFormasPago] = useState<FormaPago[]>([]);
  const [clienteId, setClienteId] = useState("");
  const [actividadId, setActividadId] = useState("");
  const [comercialId, setComercialId] = useState("");
  const [formaPagoId, setFormaPagoId] = useState("");
  const centros = useCentrosCoste(creando);
  const [centroCosteId, setCentroCosteId] = useState("");
  const [recargo, setRecargo] = useState(false);
  const [lineas, setLineas] = useState<LineaVenta[]>([lineaNueva(general)]);
  useEffect(() => setLineas((ls) => conIvaGeneral(ls, general)), [general]);

  const cargar = useCallback(() => {
    api.get<FacturaResumen[]>("/facturas").then(setFacturas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const ivaPorCodigo = useMemo(() => {
    const m = new Map<string, Impuesto>();
    for (const i of impuestos) m.set(i.codigo, i);
    return m;
  }, [impuestos]);

  // El recargo de equivalencia lo fija la ficha del cliente; sin él, se puede marcar a mano.
  const recargoDeFicha = !!clientes.find((c) => c.id === clienteId)?.recargoEquivalencia;
  const conRecargo = recargo || recargoDeFicha;

  // El régimen de IVA del cliente (intracomunitario, exportación, exento, ISP) fija el IVA de las
  // líneas que llevarían cuota, igual que hará el servidor al emitir.
  const tiposIva = useTiposIvaEmpresa(creando);
  const ivaRegimen = useMemo(() => ivaDelRegimen(clientes.find((c) => c.id === clienteId)?.regimenIva, tiposIva), [clientes, clienteId, tiposIva]);

  const cargos = useCargosDocumento({ clienteId: creando ? clienteId : "", lineas: lineasPorCalcular(lineas, impuestos, ivaRegimen), esFactura: true, recargoEquivalencia: conRecargo });

  function abrirNueva() {
    setClienteId("");
    setActividadId("");
    setComercialId("");
    setFormaPagoId("");
    setCentroCosteId("");
    setRecargo(false);
    setLineas([lineaNueva(general)]);
    cargos.empezar();
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<Actividad[]>("/actividades/visibles?area=Ventas").then(setActividades).catch(() => setActividades([]));
    api.get<ProductoOpcion[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch(() => setComerciales([]));
    api.get<FormaPago[]>("/formas-pago?uso=cobros").then(setFormasPago).catch(() => setFormasPago([]));
    setCreando(true);
  }

  async function emitir() {
    if (!clienteId) {
      toast("Selecciona un cliente.", "err");
      return;
    }
    const utiles = lineasUtiles(lineas);
    if (utiles.length === 0) {
      toast("Añade al menos una línea.", "err");
      return;
    }
    const cuerpo = {
      clienteId,
      actividadNegocioId: actividadId || null,
      comercialId: comercialId || null,
      formaPagoId: formaPagoId || null,
      centroCosteId: centroCosteId || null,
      recargoEquivalencia: conRecargo,
      lineas: utiles.map((l) => cuerpoLinea(l, codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen))),
      ...cargos.cuerpo(),
    };
    try {
      // Emitir pasa por el control de riesgo del cliente: puede avisar, bloquear o pasarla a contado.
      await riesgo.ejecutar(
        (cabeceras) => api.post("/facturas", cuerpo, cabeceras),
        () => {
          setCreando(false);
          toast("Factura emitida.", "ok");
          cargar();
        },
      );
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo emitir la factura.", "err");
    }
  }

  const hayDescuentos = !!detalle?.lineas.some((l) => l.porcentajeDescuento);

  async function abrir(f: { id: string }) {
    try {
      const d = await api.get<FacturaDetalle>(`/facturas/${f.id}`);
      setAnulando(false);
      setMotivoAnular("");
      setDetalle(d);
      cargarSaldo(d.id);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo abrir la factura.");
    }
  }

  function cargarSaldo(id: string) {
    setSaldo(null);
    api.get<Saldo>(`/facturas/${id}/saldo`).then(setSaldo).catch(() => setSaldo(null));
  }

  // Deshacer un cobro devuelve la factura a pendiente por ese importe (y permite anularla).
  async function deshacerCobro(m: MovimientoSaldo) {
    if (!detalle) return;
    if (!window.confirm(`¿Deshacer el cobro de ${eur(m.importe)} del ${fecha(m.fecha)}?`)) return;
    try {
      await api.del(`/tesoreria/movimientos/${m.id}`);
      toast("Cobro deshecho.", "ok");
      cargarSaldo(detalle.id);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo deshacer el cobro.", "err");
    }
  }

  function bajar(f: { id: string; numeroCompleto: string }, que: "pdf" | "facturae.xml") {
    const nombre = `${que === "pdf" ? "Factura" : "Facturae"}-${f.numeroCompleto.replace(/\//g, "-")}.${que === "pdf" ? "pdf" : "xml"}`;
    return descargarListado(`/facturas/${f.id}/${que}`, nombre).catch((e: Error) => toast(e.message, "err"));
  }

  async function anular() {
    if (!detalle) return;
    if (!motivoAnular.trim()) {
      toast("Indica el motivo de la anulación.", "err");
      return;
    }
    try {
      await api.post(`/facturas/${detalle.id}/anular`, { motivo: motivoAnular.trim() });
      toast("Factura anulada.", "ok");
      cargar();
      await abrir(detalle);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo anular la factura.", "err");
    }
  }

  // Rectificativa por sustitución: parte de todas las líneas de la original, con su artículo, para que el
  // stock se mueva solo por la diferencia; la original queda rectificada.
  function abrirRectificar() {
    if (!detalle) return;
    // La línea del impuesto del plástico la vuelve a poner el servidor con lo que quede.
    const aparte = detalle.lineas.some((l) => l.esImpuestoPlastico);
    setRect({
      factura: detalle,
      motivo: "",
      lineas: detalle.lineas.filter((l) => !l.esImpuestoPlastico).map((l) => ({
        productoId: l.productoId ?? null,
        descripcion: l.descripcion,
        cantidad: l.cantidad,
        precioUnitario: l.precioUnitario,
        descuento: l.porcentajeDescuento,
        codigoIva: l.codigoIva || general,
        kgPlastico: aparte ? kgRepercutidos(l.plastico) : 0,
      })),
    });
    setDetalle(null);
  }

  function setLineaRect(i: number, cambios: Partial<LineaRect>) {
    setRect((r) => (r ? { ...r, lineas: r.lineas.map((x, j) => (j === i ? { ...x, ...cambios } : x)) } : r));
  }

  async function emitirRectificativa() {
    if (!rect) return;
    if (!rect.motivo.trim()) throw new Error("Indica el motivo de la rectificación.");
    const utiles = rect.lineas.filter((l) => l.descripcion.trim() !== "" && Number(l.cantidad) > 0);
    if (utiles.length === 0) throw new Error("Deja al menos una línea con descripción y cantidad.");
    await api.post(`/facturas/${rect.factura.id}/rectificar`, {
      motivo: rect.motivo.trim(),
      lineas: utiles.map((l) => ({
        productoId: l.productoId,
        descripcion: l.descripcion,
        cantidad: Number(l.cantidad) || 0,
        precioUnitario: Number(l.precioUnitario) || 0,
        porcentajeDescuento: Number(l.descuento) || 0,
        codigoIva: l.codigoIva,
      })),
    });
    setRect(null);
    toast("Rectificativa emitida.", "ok");
    cargar();
  }

  const { total: totalRect, plastico: plasticoRect } = useMemo(() => {
    let t = 0;
    const kgPorIva = new Map<string, number>();
    const masIva = (codigo: string) => 1 + (ivaPorCodigo.get(codigo)?.porcentaje ?? 0) / 100;
    for (const l of rect?.lineas ?? []) {
      t += (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100) * masIva(l.codigoIva);
      if (l.kgPlastico) kgPorIva.set(l.codigoIva, (kgPorIva.get(l.codigoIva) ?? 0) + (Number(l.cantidad) || 0) * l.kgPlastico);
    }
    let plastico = 0;
    for (const [codigo, kg] of kgPorIva) {
      plastico += cuotaPlastico(kg);
      t += cuotaPlastico(kg) * masIva(codigo);
    }
    return { total: Math.round(t * 100) / 100, plastico };
  }, [rect, ivaPorCodigo]);

  // Se anula la factura vigente ordinaria o un ticket; la rectificativa se corrige con otra rectificativa.
  const anulable = !!detalle && detalle.estado === "Emitida" && detalle.tipo !== "Rectificativa";
  const cobros = saldo?.movimientos ?? [];

  const conPedido = !!facturas?.some((f) => f.pedidos?.length || f.referencia);
  const conAlbaran = !!facturas?.some((f) => f.albaranes?.length);
  const columnas: Columna<FacturaResumen>[] = [
    {
      clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={v.map((f) => f.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todas las facturas a la vista" />,
      render: (f) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[f.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir ${f.numeroCompleto}`} /></span>,
    },
    { clave: "num", titulo: "Número", render: (f) => <strong className="mono">{f.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (f) => f.clienteNombre },
    ...(conPedido ? [{ clave: "pedidos", titulo: "Pedido", valor: (f: FacturaResumen) => [...(f.pedidos ?? []), f.referencia ?? ""].join(" "), render: (f: FacturaResumen) => <><span className="mono">{unosCuantos(f.pedidos)}</span>{f.referencia && <span className="dato-menor">Su ref. {f.referencia}</span>}</> }] : []),
    ...(conAlbaran ? [{ clave: "albaranes", titulo: "Albarán", valor: (f: FacturaResumen) => (f.albaranes ?? []).join(" "), render: (f: FacturaResumen) => <span className="mono">{unosCuantos(f.albaranes)}</span> }] : []),
    { clave: "fecha", titulo: "Emisión", render: (f) => fecha(f.fechaEmision) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (f) => estadoPill(f.estado) },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (f) => <strong>{eur(f.total)}</strong> },
  ];

  useTituloPestana(detalle ? `${detalle.tipo === "Rectificativa" ? "Rectificativa" : "Factura"} ${detalle.numeroCompleto}` : "");
  return (
    <div>
      <RutaFicha base="/facturas" abierta={detalle?.id ?? null} alCambiarRuta={(id) => (!id ? setDetalle(null) : id === "nuevo" ? abrirNueva() : id !== detalle?.id && void abrir({ id }))} />
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Facturas</h1>
        <button className="btn small" onClick={abrirNueva}>+ Nueva factura</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {facturas === null && !error && <p className="muted">Cargando…</p>}

      {juntas.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con las facturas elegidas">
          <strong>{juntas.length === 1 ? "1 elegida" : `${juntas.length} elegidas`} · {eur(juntas.reduce((t, f) => t + f.total, 0))}</strong>
          <DocumentosJuntos clase="factura" documentos={juntas} />
          <button type="button" className="btn small terciario" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
        </div>
      )}
      {facturas && (
        <div className="tarjeta-lista">
          <DataTable nombres={["factura", "facturas"]} columnas={columnas} filas={facturas} claveFila={(f) => f.id} onFila={abrir} vacio="Aún no hay facturas." />
        </div>
      )}

      {detalle && (
        <Modal titulo={`${detalle.tipo === "Rectificativa" ? "Factura rectificativa" : "Factura"} ${detalle.numeroCompleto}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
            <div>
              <div className="muted" style={{ fontSize: 12 }}>Cliente</div>
              <strong>{detalle.clienteNombre}</strong>
              {detalle.clienteNif && <div className="mono">{detalle.clienteNif}</div>}
              {domicilioDestinatario(detalle).map((l) => (<div key={l}>{l}</div>))}
            </div>
            <div style={{ textAlign: "right" }}>
              <div className="muted" style={{ fontSize: 12 }}>Emisión</div>
              <strong>{fecha(detalle.fechaEmision)}</strong>
              {detalle.fechaOperacion && detalle.fechaOperacion !== detalle.fechaEmision && (
                <div>Operación: {fecha(detalle.fechaOperacion)}</div>
              )}
              {detalle.fechaDevengo && trimestre(detalle.fechaDevengo) !== trimestre(detalle.fechaEmision) && (
                <div>Su IVA va en el {trimestre(detalle.fechaDevengo)}</div>
              )}
              {detalle.referencia && <div>Su referencia: {detalle.referencia}</div>}
              <div style={{ marginTop: 4 }}>{estadoPill(detalle.estado)}</div>
            </div>
          </div>

          {detalle.tipo === "Rectificativa" && (
            <div style={{ marginTop: 12, padding: "8px 10px", border: "1px solid var(--line)", borderRadius: "var(--radius)" }}>
              <strong>
                {detalle.rectificaNumero
                  ? `Rectifica a la factura ${detalle.rectificaNumero}${detalle.rectificaFecha ? ` de ${fecha(detalle.rectificaFecha)}` : ""}`
                  : "Rectifica a una factura anterior"}
              </strong>
              {detalle.motivoRectificacion && <div>Motivo: {detalle.motivoRectificacion}</div>}
            </div>
          )}
          {detalle.estado === "Anulada" && detalle.motivoAnulacion && (
            <div style={{ marginTop: 12, color: "var(--neg)" }}>Motivo de la anulación: {detalle.motivoAnulacion}</div>
          )}

          <table style={{ width: "100%", borderCollapse: "collapse", marginTop: 16, fontSize: 13 }}>
            <thead>
              <tr>
                <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Descripción</th>
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Cant.</th>
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Precio</th>
                {hayDescuentos && <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Dto.</th>}
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>IVA</th>
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Base</th>
              </tr>
            </thead>
            <tbody>
              {detalle.lineas.map((l, i) => (
                <Fragment key={i}>
                {(l.albaranId || l.pedidoId) && !mismoOrigen(l, detalle.lineas[i - 1]) && (
                  <tr><td colSpan={hayDescuentos ? 6 : 5} style={{ padding: "10px 6px 2px" }}>
                    {l.albaranId && <>Albarán <Enlace a={`/albaranes/${l.albaranId}`} className="mono">{l.albaranNumero}</Enlace>{l.albaranFecha && ` del ${fecha(l.albaranFecha)}`}</>}
                    {l.pedidoId && <>{l.albaranId && " · "}Pedido <Enlace a={`/pedidos-venta/${l.pedidoId}`} className="mono">{l.pedidoNumero}</Enlace></>}
                    {l.suReferencia && ` · Su ref. ${l.suReferencia}`}
                  </td></tr>
                )}
                <tr style={{ borderBottom: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 6px" }}><DescripcionLinea linea={l} /></td>
                  <td className="num" style={{ padding: "8px 6px" }}>{cantidad(l.cantidad)}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eurPrecio(l.precioUnitario, 6)}</td>
                  {hayDescuentos && <td className="num" style={{ padding: "8px 6px" }}>{l.porcentajeDescuento ? `${cantidad(l.porcentajeDescuento)} %` : ""}</td>}
                  <td className="num" style={{ padding: "8px 6px" }}>{etiquetaCorta({ codigo: l.codigoIva, porcentaje: l.porcentajeIva })}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eur(l.base)}</td>
                </tr>
                </Fragment>
              ))}
            </tbody>
          </table>

          <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
            <TotalDocumento etiqueta="Base imponible" valor={eur(detalle.baseImponible)} />
            <TotalDocumento etiqueta={nombreImpuesto(detalle.lineas.map((l) => l.codigoIva))} valor={eur(detalle.cuotaIva)} />
            {detalle.recargoTotal > 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={eur(detalle.recargoTotal)} />}
            {detalle.retencionIrpf > 0 && <TotalDocumento etiqueta={`Retención IRPF (${detalle.porcentajeIrpf}%)`} valor={`−${eur(detalle.retencionIrpf)}`} />}
            <TotalDocumento etiqueta="Total" valor={eur(detalle.total)} fuerte />
          </div>

          <CentrosDocumento partes={detalle.centrosCoste} />

          {detalle.mencionFiscal && (
            <div className="muted" style={{ marginTop: 12, fontStyle: "italic", fontSize: 13 }}>{detalle.mencionFiscal}</div>
          )}
          {detalle.mencionPlastico && <p className="mencion-documento">{detalle.mencionPlastico}</p>}

          {saldo && (cobros.length > 0 || detalle.estado === "Emitida") && (
            <div style={{ marginTop: 16 }}>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "baseline" }}>
                <h3 style={{ margin: 0, fontSize: 14 }}>Cobros</h3>
                <span>Pendiente: <strong>{eur(saldo.pendiente)}</strong></span>
              </div>
              {cobros.length === 0 ? (
                <p style={{ margin: "6px 0 0" }}>Sin cobros registrados.</p>
              ) : (
                <table aria-label="Cobros de la factura" style={{ width: "100%", borderCollapse: "collapse", marginTop: 6, fontSize: 13 }}>
                  <tbody>
                    {cobros.map((m) => (
                      <tr key={m.id} style={{ borderBottom: "1px solid var(--line)" }}>
                        <td style={{ padding: "6px" }}>{fecha(m.fecha)}</td>
                        <td style={{ padding: "6px" }}>{m.metodo ?? ""}</td>
                        <td className="num" style={{ padding: "6px" }}>{eur(m.importe)}</td>
                        <td className="num" style={{ padding: "6px", width: 1 }}>
                          <button className="btn small secondary" onClick={() => deshacerCobro(m)}>Deshacer</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          )}

          <TrazaDocumento tipo={detalle.tipo === "Rectificativa" ? "Rectificativa" : "Factura"} id={detalle.id} version={detalle.estado} />

          {anulando && (
            <div style={{ marginTop: 16, padding: "10px 12px", border: "1px solid var(--line)", borderRadius: "var(--radius)" }}>
              <p style={{ margin: "0 0 8px" }}>
                La factura no se borra: queda <strong>anulada</strong>, se revierte su asiento y vuelve al almacén la mercancía vendida.
                {cobros.length > 0 && " Antes deshaz sus cobros."}
              </p>
              <label htmlFor="an_motivo">Motivo de la anulación</label>
              <input id="an_motivo" value={motivoAnular} onChange={(e) => setMotivoAnular(e.target.value)} />
              <div style={{ display: "flex", justifyContent: "flex-end", gap: 8, marginTop: 10 }}>
                <button className="btn small secondary" onClick={() => setAnulando(false)}>Cancelar</button>
                <button className="btn small danger" onClick={anular}>Anular factura</button>
              </div>
            </div>
          )}

          <div style={{ display: "flex", gap: 8, marginTop: 18, flexWrap: "wrap" }}>
            <button type="button" className="btn small secondary" onClick={() => void bajar(detalle, "pdf")}>Imprimir</button>
            {detalle.tipo !== "Simplificada" && detalle.clienteNif && (
              <button type="button" className="btn small ghost" onClick={() => void bajar(detalle, "facturae.xml")}>Factura electrónica</button>
            )}
            {/* Lo que se factura sin albarán se entrega con la factura. */}
            {ir && detalle.tipo === "Ordinaria" && detalle.estado !== "Anulada" && detalle.lineas.some((l) => l.productoId && !l.albaranId) && (
              <button type="button" className="btn small ghost" onClick={() => ir(`/cartas-porte/nuevo?${consultaDocumentos({ albaranes: [], facturas: [detalle.id] })}`)}>Carta de porte</button>
            )}
            {detalle.estado === "Emitida" && detalle.tipo === "Ordinaria" && (
              <button className="btn small secondary" style={{ marginLeft: "auto" }} onClick={abrirRectificar}>Rectificar…</button>
            )}
            {anulable && !anulando && (
              <button className="btn small secondary" style={detalle.tipo === "Ordinaria" ? undefined : { marginLeft: "auto" }} onClick={() => setAnulando(true)}>Anular…</button>
            )}
          </div>
        </Modal>
      )}

      {rect && (
        <Modal titulo={`Rectificar ${rect.factura.numeroCompleto}`} onGuardar={emitirRectificativa} onCerrar={() => setRect(null)} textoGuardar="Emitir rectificativa">
          <p style={{ marginTop: 0 }}>
            La rectificativa sustituye a esta factura: contabiliza solo la diferencia y hereda sus plazos y cobros. La original queda <em>rectificada</em>.
          </p>
          <label htmlFor="rc_motivo">Motivo de la rectificación</label>
          <input id="rc_motivo" value={rect.motivo} onChange={(e) => setRect({ ...rect, motivo: e.target.value })} />
          {rect.lineas.map((l, i) => (
            <div key={i} style={{ marginTop: 12, paddingTop: 10, borderTop: "1px solid var(--line)" }}>
              <label htmlFor={`rc_desc_${i}`}>Descripción</label>
              <input id={`rc_desc_${i}`} value={l.descripcion} onChange={(e) => setLineaRect(i, { descripcion: e.target.value })} />
              <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr 1fr auto", gap: 8, alignItems: "end" }}>
                <div>
                  <label htmlFor={`rc_cant_${i}`}>Cant.</label>
                  <input id={`rc_cant_${i}`} type="number" step="0.001" value={l.cantidad} onChange={(e) => setLineaRect(i, { cantidad: Number(e.target.value) })} />
                </div>
                <div>
                  <label htmlFor={`rc_prec_${i}`}>Precio €</label>
                  <input id={`rc_prec_${i}`} type="number" step="any" value={l.precioUnitario} onChange={(e) => setLineaRect(i, { precioUnitario: Number(e.target.value) })} />
                </div>
                <div>
                  <label htmlFor={`rc_dto_${i}`}>Dto %</label>
                  <input id={`rc_dto_${i}`} type="number" step="0.01" value={l.descuento} onChange={(e) => setLineaRect(i, { descuento: Number(e.target.value) })} />
                </div>
                <div>
                  <label htmlFor={`rc_iva_${i}`}>IVA</label>
                  <SelectorIva corto id={`rc_iva_${i}`} valor={l.codigoIva} opciones={deVenta} onCambio={(codigoIva) => setLineaRect(i, { codigoIva })} />
                </div>
                <button
                  className="btn small secondary"
                  title="Quitar la línea"
                  disabled={rect.lineas.length <= 1}
                  onClick={() => setRect({ ...rect, lineas: rect.lineas.filter((_, j) => j !== i) })}
                >✕</button>
              </div>
            </div>
          ))}
          <div style={{ textAlign: "right", marginTop: 12 }}>Base + {nombreImpuesto(rect.lineas.map((l) => l.codigoIva))} corregidos: <strong>{eur(totalRect)}</strong></div>
          {plasticoRect > 0 && <p className="nota-totales" role="note">Con {eur(plasticoRect)} del impuesto de los envases de plástico, que se calcula con lo que queda.</p>}
        </Modal>
      )}

      {creando && (
        <Modal ancho={780} titulo="Nueva factura" onGuardar={emitir} onCerrar={() => setCreando(false)} textoGuardar="Emitir factura">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_cliente">Cliente</label>
              <select id="f_cliente" value={clienteId} onChange={(e) => setClienteId(e.target.value)}>
                <option value="">— Selecciona un cliente —</option>
                {clientes.map((c) => (<option key={c.id} value={c.id} disabled={!!c.esPotencial}>{c.esPotencial ? `${c.nombre} (potencial: solo presupuestos)` : c.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="f_comercial">Comercial</label>
              <select id="f_comercial" value={comercialId} onChange={(e) => setComercialId(e.target.value)}>
                <option value="">— Sin comercial —</option>
                {comerciales.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
              </select>
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_forma">Forma de pago</label>
              <select id="f_forma" value={formaPagoId} onChange={(e) => setFormaPagoId(e.target.value)}>
                <option value="">— Por defecto —</option>
                {formasPago.map((f) => (<option key={f.id} value={f.id}>{f.nombre}</option>))}
              </select>
            </div>
            {actividades.length > 0 && (
              <div>
                <label htmlFor="f_actividad">Actividad</label>
                <select id="f_actividad" value={actividadId} onChange={(e) => setActividadId(e.target.value)}>
                  <option value="">Según el cliente</option>
                  {actividades.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
                </select>
              </div>
            )}
            {centros.length > 0 && (
              <div>
                <label htmlFor="f_centro">Centro de coste</label>
                <SelectorCentroCoste id="f_centro" centros={centros} valor={centroCosteId} onCambio={setCentroCosteId} vacio="Según los artículos" />
              </div>
            )}
          </div>
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 12 }} title={recargoDeFicha ? "El cliente está en recargo de equivalencia según su ficha" : undefined}>
            <input id="f_recargo" type="checkbox" style={{ width: "auto" }} checked={conRecargo} disabled={recargoDeFicha} onChange={(e) => setRecargo(e.target.checked)} />
            Recargo de equivalencia (cliente minorista)
          </label>

          <EditorLineasVenta value={lineas} onChange={setLineas} productos={productos} impuestos={impuestos} clienteId={clienteId} ivaRegimen={ivaRegimen} conRecargo={conRecargo} cargos={cargos} />
        </Modal>
      )}
      {riesgo.dialogo}
    </div>
  );
}
