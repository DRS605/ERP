import { Fragment, useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { CentrosDocumento } from "../components/CentroCoste";
import { nombreIncoterm } from "../components/CabeceraVenta";
import { EnEuros } from "../components/CampoDivisa";
import { CambiarPorFactura } from "../components/CambiarPorFactura";
import { CobroDeFactura, CobroDeSusTickets } from "../components/CobroDeFactura";
import { DescripcionLinea } from "../components/DescripcionLinea";
import { partesDetalle } from "../lib/cargosVenta";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { metodoDeMedio, RegistrarCobro } from "../components/RegistrarCobro";
import { RegistroFiscal } from "../components/RegistroFiscal";
import { TotalesFactura } from "../components/TotalesFactura";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { OtrosDisenos } from "../components/OtrosDisenos";
import type { TicketCanjeable } from "../lib/canje";
import { consultaDocumentos } from "../lib/cartasPorte";
import { api } from "../lib/cliente";
import { PORTES } from "../lib/comercioExterior";
import {
  cuerpoFactura, domicilioDestinatario, enSuMoneda, faltaPorRepartir, formularioDeFactura, mismoOrigen, motivoRectificacion, nombreTipoFactura, situacionFactura, type CobroFactura, type Factura, type SuplidoFactura, type FormularioFactura, type LineaFactura,
} from "../lib/facturas";
import { rutaDevolver } from "../lib/devolucionesVenta";
import { rutaReclamar } from "../lib/reclamacionesVenta";
import type { FormaPago } from "../lib/formasPago";
import { cantidad, fecha, fechaHora, trimestre } from "../lib/format";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { etiquetaCorta, nombreImpuesto } from "../lib/impuestos";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, dineroEn, monedaDe, textoMoneda, useDinero } from "../lib/moneda";
import { rutaRectificar } from "../lib/rectificar";
import { redondear } from "../lib/redondeo";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Una factura emitida: lo que dice, cuándo y cómo se cobra, de dónde sale y su registro ante Hacienda. Lo que ya se ha declarado no se toca; el cobro, la referencia y las notas sí. */
export function FichaFactura({ id, onCerrar, onCambio }: Props) {
  const [factura, setFactura] = useState<Factura | null>(null);
  const [cobro, setCobro] = useState<CobroFactura | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(async () => {
    const [f, c] = await Promise.all([api.get<Factura>(`/facturas/${id}`), api.get<CobroFactura>(`/facturas/${id}/cobro`).catch(() => null)]);
    setFactura(f);
    setCobro(c?.vencimientos ? c : null);
  }, [id]);
  useEffect(() => void leer().catch((e: Error) => setError(e.message)), [leer]);
  if (!factura) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Factura" pestanas={[{ id: "factura", titulo: "Factura", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Emitida factura={factura} cobro={cobro} onCerrar={onCerrar} onCambio={async () => { await leer(); onCambio(); }} />;
}

function Emitida({ factura, cobro, onCerrar, onCambio }: { factura: Factura; cobro: CobroFactura | null; onCerrar: () => void; onCambio: () => Promise<void> }) {
  const toast = useToast();
  const ir = useIr();
  // Se ve en la moneda en la que la paga el cliente. Lo que se declara y se cobra va en euros.
  const f = useMemo(() => enSuMoneda(factura), [factura]);
  const moneda = useMemo(() => monedaDe(factura), [factura]);
  const { dinero } = dineroEn(factura.divisa);
  const vale = f.estado === "Emitida";
  const puede = sesion.tienePermiso("factura.emitir");
  // Lo de una factura a cambio de tickets se cobra, se corrige y se devuelve en ellos.
  const esVenta = !f.esCanje;
  const puedeCobrar = vale && esVenta && sesion.tienePermiso("cobro.registrar");
  const edita = puede && vale;
  const [form, setForm] = useState<FormularioFactura>(() => formularioDeFactura(f));
  const [dialogo, setDialogo] = useState<"anular" | "enviar" | null>(null);
  const [cobrando, setCobrando] = useState(false);
  const [canjear, setCanjear] = useState<TicketCanjeable[] | null>(null);
  const [formasPago, setFormasPago] = useState<FormaPago[]>([]);
  useEffect(() => setForm(formularioDeFactura(f)), [f]);
  useEffect(() => {
    if (edita || puedeCobrar) api.get<FormaPago[]>("/formas-pago?uso=cobros").then((l) => setFormasPago(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, [edita, puedeCobrar]);

  const poner = (cambio: Partial<FormularioFactura>) => setForm((x) => ({ ...x, ...cambio }));
  const cambiada = puede && JSON.stringify(cuerpoFactura(form)) !== JSON.stringify(cuerpoFactura(formularioDeFactura(f)));
  async function guardar() {
    if (edita && faltaPorRepartir(form.plazos, f.total) !== 0) throw new ErrorFicha(`Los vencimientos deben sumar ${dinero(f.total)}.`, "cobro");
    if (form.plazos.some((p) => !p.fecha)) throw new ErrorFicha("Indica la fecha de cada vencimiento.", "cobro");
    await api.put(`/facturas/${f.id}/gestion`, cuerpoFactura(form));
    await onCambio();
    toast("Factura guardada.", "ok");
  }
  async function cobrar() {
    if (cambiada) await guardar();
    setCobrando(true);
  }

  const correcciones = f.correcciones ?? [];
  // Con el IVA recuperado porque no la pagan, no se corrige sin volver a repercutirlo.
  const ivaRecuperado = correcciones.some((c) => c.deImpago) && redondear(correcciones.reduce((t, c) => t + (c.deImpago ? c.cambia?.base ?? 0 : 0), 0)) !== 0;
  const nombre = `${f.tipo === "Rectificativa" ? "Factura rectificativa" : nombreTipoFactura(f.tipo)} ${f.numeroCompleto}`;
  const bajar = (que: "pdf" | "facturae.xml", consulta = "") =>
    void descargarListado(`/facturas/${f.id}/${que}${consulta}`, `${que === "pdf" ? "Factura" : "Facturae"}-${f.numeroCompleto.replace(/\//g, "-")}.${que === "pdf" ? "pdf" : "xml"}`).catch((e: Error) => toast(e.message, "err"));
  const situacion = cobro ? situacionFactura({ ...cobro, recuperaIva: f.rectificacion?.deImpago && !f.rectificacion.vuelveARepercutirId }) : { nombre: f.estado, clase: vale ? "ok" : f.estado === "Anulada" ? "err" : "" };
  // Un ticket, o la rectificativa que ocupa su lugar, se puede cambiar por una factura.
  const seCambia = edita && !f.canjeadaEnId && f.total > 0 && (f.tipo === "Simplificada" || (f.rectificacion?.tipo === "R5" && f.rectificacion.metodo === "Sustitucion"));
  const comoTicket: TicketCanjeable = { id: f.id, numero: f.numeroCompleto, fecha: f.fechaEmision, clienteId: f.clienteId ?? null, cliente: f.clienteId ? f.clienteNombre : null, total: f.total };
  // Lo que se le ha corregido después de cambiarlo y no se le ha dicho todavía al cliente en otra factura.
  const sinSuFactura = f.canjeadaEnId && puede ? correcciones.filter((c) => c.metodo === "Diferencias" && !c.facturaId) : [];
  // Lo que se factura sin albarán se entrega con la factura.
  const conCarta = f.tipo === "Ordinaria" && esVenta && f.estado !== "Anulada" && f.lineas.some((l) => l.productoId && !l.albaranId);
  const pendiente = cobro?.pendiente ?? 0;
  const conEntrega = f.almacenNombre || f.direccionEnvio || f.transportistaNombre || f.incoterm || (f.portes && f.portes !== "NoAplica");

  const recibe = f.lineas.find((l) => l.entregadoANombre === f.entregadoA)?.entregadoAId;
  const datos: [string, ReactNode][] = [
    ["Cliente", <>{f.clienteId ? <Enlace a={`/clientes/${f.clienteId}`}>{f.clienteNombre}</Enlace> : f.clienteNombre}{[f.clienteNif, ...domicilioDestinatario(f)].filter(Boolean).map((l) => <span key={l} className="dato-menor">{l}</span>)}</>],
    ["Entregado a", f.entregadoA && <>{recibe ? <Enlace a={`/clientes/${recibe}`}>{f.entregadoA}</Enlace> : f.entregadoA}</>],
    ["Emisión", fecha(f.fechaEmision)],
    ["Operación", f.fechaOperacion && f.fechaOperacion !== f.fechaEmision && fecha(f.fechaOperacion)],
    ["Periodo", f.periodoDesde && f.periodoHasta && `${fecha(f.periodoDesde)} – ${fecha(f.periodoHasta)}`],
    ["Origen", f.facturaRecurrenteId && <Enlace a={`/facturas-recurrentes/${f.facturaRecurrenteId}`}>una factura periódica</Enlace>],
    ["IVA", f.fechaDevengo && trimestre(f.fechaDevengo) !== trimestre(f.fechaEmision) && `En el ${trimestre(f.fechaDevengo)}`],
    ["Devolución", f.devolucionVentaId && <Enlace a={`/devoluciones/${f.devolucionVentaId}`} className="mono entero">{f.devolucionVentaNumero}</Enlace>],
    ["Comercial", f.comercialNombre],
    ["Forma de pago", f.formaPagoNombre],
    ["Divisa", textoMoneda(f)],
    ["Emitida en", nombreDeIdioma(f.idioma).toLowerCase()],
    ["Pronto pago", !!f.descuentoProntoPago && `${cantidad(f.descuentoProntoPago)} %`],
    ["Enviada", f.tipo !== "Simplificada" && (f.enviadaEn ? <>{fechaHora(f.enviadaEn)}<span className="dato-menor">{f.enviadaA}</span></> : vale && "Sin enviar")],
    ["Referencia del cliente", !edita && f.referencia],
  ];

  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo={nombre} sigueAbierta soloLectura={!puede} onCerrar={onCerrar} onGuardar={guardar}
        principal={puedeCobrar && pendiente > 0 ? { texto: "Registrar cobro", onHacer: cobrar } : undefined}
        subtitulo={<><span>{f.clienteNombre}</span><span>· {fecha(f.fechaEmision)}</span><span>· {dinero(f.total)}</span><span className={`pill ${situacion.clase}`}>{situacion.nombre}</span></>}
        acciones={
          <>
            {/* La rectificativa se corrige con otra rectificativa, no se anula. Y una factura corregida en parte, tampoco: se le quita lo que queda. */}
            {edita && f.tipo !== "Rectificativa" && correcciones.length === 0 && !f.canjeadaEnId && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular…</button>}
            {edita && ir && esVenta && f.rectificacion?.metodo !== "Diferencias" && !ivaRecuperado && <button type="button" className="btn small terciario" onClick={() => ir(rutaRectificar([f.id]))}>Rectificar</button>}
            {edita && ir && esVenta && f.tipo !== "Rectificativa" && f.lineas.some((l) => l.productoId) && <button type="button" className="btn small terciario" onClick={() => ir(rutaDevolver("factura", f.id))}>Devolver</button>}
            {edita && ir && esVenta && f.tipo !== "Rectificativa" && <button type="button" className="btn small terciario" onClick={() => ir(rutaReclamar("factura", f.id))}>Reclamación</button>}
            {seCambia && <button type="button" className="btn small secondary" onClick={() => setCanjear([comoTicket])}>Cambiar por factura</button>}
            {puede && ir && f.tipo === "Ordinaria" && esVenta && f.clienteId && <button type="button" className="btn small terciario" onClick={() => ir(`/facturas/nuevo?copia=${f.id}`)}>Copiar</button>}
            {ir && conCarta && <button type="button" className="btn small terciario" onClick={() => ir(`/cartas-porte/nuevo?${consultaDocumentos({ albaranes: [], facturas: [f.id] })}`)}>Carta de porte</button>}
            {f.tipo !== "Simplificada" && f.clienteNif && <button type="button" className="btn small terciario" onClick={() => bajar("facturae.xml")}>Factura electrónica</button>}
            {puede && f.estado !== "Anulada" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>Enviar</button>}
            {nombreDeIdioma(f.idioma) && <button type="button" className="btn small terciario" onClick={() => bajar("pdf", EN_ESPANOL)}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={() => bajar("pdf")}>Imprimir</button>
            <OtrosDisenos tipo="Factura" onElegir={(diseno) => bajar("pdf", `?diseno=${diseno}`)} />
          </>
        }
        pestanas={[
          {
            id: "factura", titulo: "Factura",
            contenido: (
              <>
                {f.estado === "Anulada" && <p className="aviso error" role="note"><span>Esta factura está anulada.{f.motivoAnulacion && ` Motivo de la anulación: ${f.motivoAnulacion}`}</span></p>}
                <NotasCanje factura={f} />
                <NotasRectificacion factura={f} />
                {sinSuFactura.map((c) => (
                  <p key={c.id} className="aviso" role="note">
                    <span>La corrección de la {c.numero} no figura en ninguna factura del cliente.</span>
                    <button type="button" className="btn small secondary" onClick={() => setCanjear([{ id: c.id, numero: c.numero, fecha: c.fecha, clienteId: null, cliente: null, total: c.cambia?.total ?? 0, corrige: [f.numeroCompleto] }])}>Crear factura</button>
                  </p>
                ))}
                <DatosDocumento datos={datos} />
                {edita && (
                  <div className="rejilla">
                    <Campo etiqueta="Pedido o referencia del cliente" id="fa_referencia" ancho={3}><input id="fa_referencia" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
                  </div>
                )}
                <h3 className="seccion-ficha">Líneas</h3>
                <Lineas factura={f} />
                <TotalesFactura base={f.baseImponible} impuestos={f.impuestos} cuota={f.cuotaIva} nombre={nombreImpuesto(f.lineas.map((l) => l.codigoIva))} recargo={f.recargoTotal} porcentajeIrpf={f.porcentajeIrpf} retencion={f.retencionIrpf} suplidos={f.suplidos} total={f.total} />
                <SuplidosDeDentro suplidos={f.suplidos} />
                <EnEuros total={f.total} enEuros={factura.total} />
                <CentrosDocumento partes={f.centrosCoste} />
                {f.mencionFiscal && <p className="mencion-documento">{f.mencionFiscal}</p>}
                {f.mencionPlastico && <p className="mencion-documento">{f.mencionPlastico}</p>}
              </>
            ),
          },
          {
            id: "cobro", titulo: esVenta ? "Vencimientos y cobros" : "Cobros",
            contenido: !esVenta ? <CobroDeSusTickets cobro={cobro} /> : <CobroDeFactura factura={f} cobro={cobro} form={form} poner={poner} formasPago={formasPago} edita={edita} puedeCobrar={puedeCobrar} onCambio={() => void onCambio()} />,
          },
          ...(conEntrega ? [{
            id: "entrega", titulo: "Entrega",
            contenido: <DatosDocumento datos={[
              ["Origen", f.almacenNombre && (f.almacenId ? <Enlace a={`/almacenes/${f.almacenId}`}>{f.almacenNombre}</Enlace> : f.almacenNombre)], ["Dirección de envío", f.direccionEnvio],
              ["Transportista", f.transportistaNombre && (f.transportistaId ? <Enlace a={`/transportistas/${f.transportistaId}`}>{f.transportistaNombre}</Enlace> : f.transportistaNombre)],
              ["Portes", f.portes !== "NoAplica" && PORTES.find((x) => x.valor === f.portes)?.nombre], ["Incoterm", nombreIncoterm(f.incoterm ?? null)],
            ]} />,
          }] : []),
          { id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo={f.tipo === "Rectificativa" ? "Rectificativa" : "Factura"} id={f.id} version={f.estado} /> },
          ...(f.huella ? [{ id: "registro", titulo: "Registro fiscal", contenido: <RegistroFiscal factura={f} /> }] : []),
          {
            id: "notas", titulo: "Notas",
            contenido: (
              <>
                {f.observaciones && <><h3 className="seccion-ficha">Observaciones de la factura</h3><p className="observaciones-documento">{f.observaciones}</p></>}
                {puede ? (
                  <div className="rejilla">
                    <Campo etiqueta="Notas internas" id="fa_notas" ancho={6}><textarea id="fa_notas" rows={6} maxLength={1000} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo>
                  </div>
                ) : f.notasInternas ? <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{f.notasInternas}</p></> : !f.observaciones && <p className="vacio-ficha">Sin notas.</p>}
              </>
            ),
          },
        ]} />
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${f.numeroCompleto}`} textoAceptar="Anular factura" onCancelar={() => setDialogo(null)}
          onAceptar={async (motivo) => { await api.post(`/facturas/${f.id}/anular`, { motivo }); setDialogo(null); await onCambio(); toast("Factura anulada.", "ok"); }}>
          La factura no se elimina: queda <strong>anulada</strong>, se revierte su asiento y la mercancía vuelve al almacén.{!!cobro?.cobros.length && " Requiere deshacer antes sus cobros."}
        </DialogoMotivo>
      )}
      {dialogo === "enviar" && <EnviarDocumento que={`la factura ${f.numeroCompleto}`} ruta={`/facturas/${f.id}`} idioma={f.idioma} onCerrar={() => setDialogo(null)} onEnviado={() => void onCambio()} />}
      {canjear && <CambiarPorFactura tickets={canjear} onHecha={() => void onCambio()} onCerrar={() => setCanjear(null)} />}
      {cobrando && cobro && (
        <RegistrarCobro factura={f} plazos={cobro.vencimientos} soloElPrimero cuentaId={f.cuentaCobro?.cuentaId} metodo={metodoDeMedio(formasPago.find((x) => x.id === f.formaPagoId)?.medio)} onCerrar={() => setCobrando(false)}
          onHecho={() => { setCobrando(false); void onCambio(); }} />
      )}
    </ContextoMoneda.Provider>
  );
}

/** A cambio de qué tickets se hizo, o por qué factura se cambió. */
function NotasCanje({ factura: f }: { factura: Factura }) {
  const { dinero } = useDinero();
  if (f.canjeadaEnId) {
    return <p className="aviso" role="note"><span>{f.tipo === "Rectificativa" ? "En la factura" : "Canjeado por la factura"} <Enlace a={`/facturas/${f.canjeadaEnId}`} className="mono">{f.canjeadaEnNumero}</Enlace>, en poder del cliente.</span></p>;
  }
  if (!f.esCanje) return null;
  const tickets = f.canjeados ?? [];
  const enlace = (t: { id: string; numero: string }) => <Enlace a={`/facturas/${t.id}`} className="mono">{t.numero}</Enlace>;
  const [uno] = tickets;
  return (
    <div className="aviso" role="note">
      <span>
        {tickets.length === 1 ? <>Factura de canje {uno.esRectificativa ? "de la" : "del ticket"} {enlace(uno)} del {fecha(uno.fecha)}.</> : `Emitida en canje de ${tickets.length} tickets:`}
        {tickets.length > 1 && tickets.map((t) => <span key={t.id} className="dato-menor">{enlace(t)} del {fecha(t.fecha)}: {dinero(t.total)}</span>)}
        <span className="dato-menor">Factura de tickets: los cobros, las devoluciones y las correcciones se gestionan en {tickets.length === 1 ? "él" : "ellos"}.</span>
      </span>
    </div>
  );
}

/** A qué factura corrige o qué rectificativas la corrigen a ella, y en cuánto. */
function NotasRectificacion({ factura: f }: { factura: Factura }) {
  const { dinero } = useDinero();
  const correcciones = (f.correcciones ?? []).filter((c) => !c.deImpago);
  const recuperaciones = (f.correcciones ?? []).filter((c) => c.deImpago);
  const enlace = (x: { id: string; numero: string }) => <Enlace a={`/facturas/${x.id}`} className="mono">{x.numero}</Enlace>;
  if (f.estado === "Rectificada") {
    const [suya] = correcciones;
    return <p className="aviso" role="note"><span>La sustituye {suya ? <>la {enlace(suya)} del {fecha(suya.fecha)}</> : "su rectificativa"}, que hereda sus vencimientos y sus cobros.</span></p>;
  }

  if (f.tipo !== "Rectificativa") {
    const suIva = recuperaciones.length > 0 && (
      <p className="aviso" role="note">
        <span>
          {recuperaciones.map((c, i) => <Fragment key={c.id}>{i > 0 && " "}{(c.cambia?.base ?? 0) < 0 ? "IVA recuperado con" : "IVA repercutido de nuevo con"} la {enlace(c)} del {fecha(c.fecha)}: {dinero(Math.abs((c.cambia?.iva ?? 0) + (c.cambia?.recargo ?? 0)))}.</Fragment>)}
          <span className="dato-menor">El cliente sigue debiendo la base. <Enlace a="/iva-impagados?ver=recuperado">IVA de impagados</Enlace></span>
        </span>
      </p>
    );
    if (correcciones.length === 0) return suIva || null;
    return (
      <>
      <p className="aviso" role="note">
        <span>
          Corregida en parte por {correcciones.map((c, i) => <Fragment key={c.id}>{i > 0 && (i === correcciones.length - 1 ? " y " : ", ")}la {enlace(c)} del {fecha(c.fecha)}, de {dinero(c.cambia?.total)}</Fragment>)}. El resto de la factura no cambia.
          <span className="dato-menor">Saldo previsto: {dinero(redondear(correcciones.reduce((t, c) => t + (c.cambia?.total ?? 0), f.total)))}.</span>
        </span>
      </p>
      {suIva}
      </>
    );
  }

  const r = f.rectificacion;
  const motivo = motivoRectificacion(f);
  if (r?.deImpago) {
    return (
      <div className="aviso" role="note">
        <span>
          {r.vuelveARepercutirId ? "Repercute de nuevo el IVA recuperado" : "Recuperación del IVA impagado"} de {r.facturas.length === 1 ? <>la factura {enlace(r.facturas[0])} del {fecha(r.facturas[0].fecha)}</> : `${r.facturas.length} facturas`}: {dinero(Math.abs(r.importe.iva + r.importe.recargo))}. La venta no cambia.{motivo && ` Motivo: ${motivo}`}
          {r.facturas.length > 1 && r.facturas.map((x) => <span key={x.id} className="dato-menor">{enlace(x)} del {fecha(x.fecha)}: {dinero(Math.abs((x.cambia?.iva ?? 0) + (x.cambia?.recargo ?? 0)))}</span>)}
          <span className="dato-menor">Clave de declaración: {r.tipo}.{!r.vuelveARepercutirId && (r.comunicacionAeat ? ` Comunicada a la AEAT el ${fecha(r.comunicacionAeat.fecha)}${r.comunicacionAeat.justificante ? `, justificante ${r.comunicacionAeat.justificante}` : ""}.` : " Pendiente de registrar la comunicación a la AEAT.")} <Enlace a="/iva-impagados?ver=recuperado">IVA de impagados</Enlace></span>
        </span>
      </div>
    );
  }

  if (r?.metodo === "Diferencias") {
    return (
      <div className="aviso" role="note">
        <span>
          Incluye solo los cambios de {r.facturas.length === 1 ? <>la factura {enlace(r.facturas[0])} del {fecha(r.facturas[0].fecha)}, cuyo resto no cambia</> : `${r.facturas.length} facturas, cuyo resto no cambia`}.{motivo && ` Motivo: ${motivo}`}
          {r.facturas.length > 1 && r.facturas.map((x) => <span key={x.id} className="dato-menor">{enlace(x)} del {fecha(x.fecha)}: {dinero(x.cambia?.total)}</span>)}
          <span className="dato-menor">Clave de declaración: {r.tipo}.{f.vuelveMercancia === false && " La mercancía no ha vuelto al almacén."}</span>
        </span>
      </div>
    );
  }

  return (
    <p className="aviso" role="note">
      <span>
        Rectifica a la factura {f.rectificaNumero && f.rectificaFacturaId ? enlace({ id: f.rectificaFacturaId, numero: f.rectificaNumero }) : f.rectificaNumero ?? "anterior"}
        {f.rectificaFecha && ` del ${fecha(f.rectificaFecha)}`}.{motivo && ` Motivo: ${motivo}`}
        {r && <span className="dato-menor">Importe de la rectificación: {dinero(r.importe.total)}, con una base de {dinero(r.importe.base)}. Clave de declaración: {r.tipo}.{f.vuelveMercancia === false && " La mercancía no ha vuelto al almacén."}</span>}
      </span>
    </p>
  );
}

/** Lo que se factura, con el albarán, el pedido o el presupuesto de los que sale cada parte. */
function Lineas({ factura: f }: { factura: Factura }) {
  const { dinero, unitario } = useDinero();
  const conDto = f.lineas.some((l) => l.porcentajeDescuento);
  // El concepto adicional de una línea va con ella: no dice de dónde sale.
  const anterior = (i: number) => f.lineas.slice(0, i).filter((l) => !l.cargoDeLineaId).slice(-1)[0];
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas">
        <thead>
          <tr><th>Descripción</th><th className="num">Cantidad</th><th className="num">Precio</th>{conDto && <th className="num">Dto. %</th>}<th>{nombreImpuesto(f.lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th></tr>
        </thead>
        <tbody>
          {f.lineas.map((l, i) => (
            <Fragment key={i}>
              {(l.albaranId || l.pedidoId || l.presupuestoId || l.ticket) && !mismoOrigen(l, anterior(i)) && <tr className="origen-lineas"><td colSpan={conDto ? 6 : 5}><Origen linea={l} conReceptor={!f.entregadoA} /></td></tr>}
              <tr className={l.cargoDeLineaId ? "concepto-linea" : undefined}>
                <td data-titulo="Descripción"><DescripcionLinea linea={l} a={l.productoId ? `/productos/${l.productoId}` : null} /><DeDentro linea={l} />{l.rectificaNumero && <span className="dato-menor">Corrige la <span className="mono">{l.rectificaNumero}</span></span>}</td>
                <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                <td data-titulo="Precio" className="num">{unitario(l.precioUnitario, 6)}</td>
                {conDto && <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>}
                <td data-titulo="Impuesto">{etiquetaCorta({ codigo: l.codigoIva, porcentaje: l.porcentajeIva })}</td>
                <td data-titulo="Base" className="num">{dinero(l.base)}</td>
              </tr>
            </Fragment>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** A quién se le pagó cada suplido y en qué cuenta está. */
function SuplidosDeDentro({ suplidos = [] }: { suplidos: SuplidoFactura[] | undefined }) {
  const partes = suplidos.map((s) => ({ s, suyas: partesDetalle({ ...s, cuenta: s.cuentaContable, destino: "Suplido" }) })).filter((x) => x.suyas.length > 0);
  return partes.length === 0 ? null : <p className="nota-totales" role="note">Datos internos: {partes.map(({ s, suyas }) => `${s.concepto}, ${suyas.join(", ")}`).join("; ")}.</p>;
}

/** Lo que tiene la línea de un cargo o abono de puertas adentro. */
function DeDentro({ linea }: { linea: LineaFactura }) {
  const partes = partesDetalle({ ...linea, cuenta: linea.cuentaContable, destino: "Aparte" });
  return partes.length === 0 ? null : <span className="dato-menor">Datos internos: {partes.join(", ")}</span>;
}

/** @param conReceptor Lo recibieron varios clientes: se dice cuál en cada parte. */
function Origen({ linea: l, conReceptor }: { linea: LineaFactura; conReceptor: boolean }) {
  return (
    <>
      {l.ticket && <>{l.ticket.esRectificativa ? "Corregido en la" : "Ticket"} <Enlace a={`/facturas/${l.ticket.id}`} className="mono">{l.ticket.numero}</Enlace> del {fecha(l.ticket.fecha)}{(l.albaranId || l.pedidoId || l.presupuestoId) && " · "}</>}
      {l.albaranId && <>Albarán <Enlace a={`/albaranes/${l.albaranId}`} className="mono">{l.albaranNumero}</Enlace>{l.albaranFecha && ` del ${fecha(l.albaranFecha)}`}</>}
      {l.pedidoId && <>{l.albaranId && " · "}Pedido <Enlace a={`/pedidos-venta/${l.pedidoId}`} className="mono">{l.pedidoNumero}</Enlace></>}
      {l.presupuestoId && <>{(l.albaranId || l.pedidoId) && " · "}Presupuesto <Enlace a={`/presupuestos/${l.presupuestoId}`} className="mono">{l.presupuestoNumero}</Enlace></>}
      {l.suReferencia && ` · Su ref. ${l.suReferencia}`}
      {conReceptor && l.entregadoANombre && ` · Entregado a ${l.entregadoANombre}`}
    </>
  );
}
