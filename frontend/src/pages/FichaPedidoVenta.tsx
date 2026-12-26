import { useCallback, useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { CamposEnvio, CamposNotas, nombreIncoterm, useMaestrosVenta } from "../components/CabeceraVenta";
import { ClienteDocumento } from "../components/ClienteDocumento";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { DarPorServido } from "../components/DarPorServido";
import { CamposPedido, usePersonas } from "../components/DatosPedido";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { DatosDocumento, LineasLeidas, TotalesLeidos } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { facturasEmitidas, type FacturaHecha } from "../components/FacturarAlbaranes";
import { ErrorFicha, Ficha } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { RecuperarLineas } from "../components/RecuperarLineas";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { cargosGuardados, useCargosDocumento } from "../lib/cargosVenta";
import { textoCentro } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { PORTES } from "../lib/comercioExterior";
import { cantidad, fecha } from "../lib/format";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { useImpuestos } from "../lib/impuestos";
import { conRecuperadas, ivaDeLinea, lineasPorCalcular, type DocumentoRecuperable, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, enLaDeSusDocumentos, monedaDe, textoMoneda, useCambioDeDivisa, useMonedaDeVenta } from "../lib/moneda";
import { aQuienSeFactura, avisoOtrosPagadores, useCambioDePagador, usePagador } from "../lib/pagadorVenta";
import {
  conEntregas, cuerpoPedido, faltaEnPedido, formularioDePedido, nombreVia, porServir, situacionDe, textoCarga, useCargosDePresupuestos, type FormularioPedido, type LineaPedido, type ParaPedido, type PedidoVenta,
} from "../lib/pedidosVenta";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Un pedido de venta: qué pide el cliente, cuándo lo quiere, qué ha salido ya y qué documentos ha dado. Mientras quede algo por facturar se puede cambiar. */
export function FichaPedidoVenta({ id, onCerrar, onCambio }: Props) {
  const [pedido, setPedido] = useState<PedidoVenta | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<PedidoVenta>(`/pedidos-venta/${id}`).then(setPedido), [id]);
  useEffect(() => {
    let vigente = true;
    api.get<PedidoVenta>(`/pedidos-venta/${id}`).then((p) => vigente && setPedido(p)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  if (!pedido) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Pedido de venta" pestanas={[{ id: "pedido", titulo: "Pedido", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Pedido pedido={pedido} onCerrar={onCerrar} onCambio={(p) => { if (p) setPedido(p); else void leer(); onCambio(); }} />;
}

function Pedido({ pedido: p, onCerrar, onCambio }: { pedido: PedidoVenta; onCerrar: () => void; onCambio: (cambiado?: PedidoVenta) => void }) {
  const toast = useToast();
  const ir = useIr();
  const riesgo = useControlRiesgo();
  const puede = sesion.tienePermiso("factura.emitir");
  const edita = puede && !!p.puedeCambiarse;
  const [form, setForm] = useState<FormularioPedido>(() => formularioDePedido(p));
  const [dialogo, setDialogo] = useState<"cancelar" | "servido" | "enviar" | "recuperar" | null>(null);
  const [documentos, setDocumentos] = useState<DocumentoRecuperable[]>([]);
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const maestros = useMaestrosVenta(edita);
  const { impuestos } = useImpuestos(edita);
  const tiposIva = useTiposIvaEmpresa(edita);
  const pagador = usePagador(edita ? form.facturarAId : "", cliente, tiposIva, { otro: p.facturarAId ? { id: p.facturarAId, nombre: p.facturarANombre ?? "" } : null, formaPago: p.formaPagoCliente });
  const { ivaRegimen } = pagador;
  const direcciones = useDireccionesEnvio(edita ? cliente?.sujetoId : null);
  const personas = usePersonas(edita ? cliente?.sujetoId : null);
  useEffect(() => {
    if (!edita) return;
    api.get<Cliente>(`/clientes/${p.clienteId}`).then((c) => setCliente(c ?? null)).catch(() => undefined);
  }, [p.clienteId, edita]);

  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  // Con algo ya entregado, los cargos y abonos no se reparten de nuevo.
  const cerrados = !!p.conMovimiento;
  const moneda = useMonedaDeVenta(form, form.fecha, p);
  const cargos = useCargosDocumento({ clienteId: p.puedeCambiarse ? p.clienteId : "", facturarAId: aQuienSeFactura(form.facturarAId), lineas: edita ? lineasPorCalcular(form.lineas, suIva) : [], articulos: form.lineas.map((l) => l.productoId), fecha: form.fecha, repartidos: cerrados, moneda });
  const { empezar } = cargos;
  useCargosDePresupuestos(cargos, form.lineas, documentos, cerrados);
  useEffect(() => {
    setForm(formularioDePedido(p));
    empezar(p.clienteId, p.cargos);
  }, [p, empezar]);

  const poner = (cambio: Partial<FormularioPedido>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const cambiarPagador = useCambioDePagador({ form, poner, setLineas, cargos, cliente, actual: pagador, tiposIva, impuestos });
  const cambiarDivisa = useCambioDeDivisa({ form, poner, setLineas, cargos, moneda, fecha: form.fecha, guardada: p });
  const cuerpo = () => ({ ...cuerpoPedido(form, suIva), cargos: cerrados ? null : cargos.cuerpo().cargos });
  const guardado = () => ({ ...cuerpoPedido(formularioDePedido(p), suIva), cargos: cerrados ? null : cargosGuardados(p) });
  const cambiado = edita && JSON.stringify(cuerpo()) !== JSON.stringify(guardado());

  /** Null si el riesgo del cliente lo para: lo decide quien contesta al aviso. */
  async function guardar(confirmar = false): Promise<PedidoVenta | null> {
    const falta = faltaEnPedido(form.lineas);
    if (falta) throw new ErrorFicha(falta, "pedido");
    let hecho: PedidoVenta | null = null;
    await riesgo.ejecutar((cabeceras) => api.put<PedidoVenta>(`/pedidos-venta/${p.id}`, { ...cuerpo(), confirmar }, cabeceras), (g) => {
      hecho = g;
      onCambio(g);
      toast(confirmar ? "Pedido confirmado." : "Pedido guardado.", "ok");
    });
    return hecho;
  }
  /** Lo que se ha escrito se guarda antes de entregarlo o facturarlo. */
  const alDia = async () => (cambiado ? await guardar() : p);
  async function entregar() {
    if (await alDia()) ir?.(`/albaranes/nuevo?pedido=${p.id}`);
  }
  async function facturar() {
    if (!(await alDia())) return;
    await riesgo.ejecutar((cabeceras) => api.post<FacturaHecha>(`/pedidos-venta/${p.id}/facturar`, {}, cabeceras), (f) => {
      onCambio();
      toast(facturasEmitidas([f]), "ok");
    });
  }
  async function recuperar() {
    setDocumentos((await api.get<ParaPedido>(`/pedidos-venta/nuevo?clienteId=${p.clienteId}`)).documentos ?? []);
    setDialogo("recuperar");
  }
  const guardadas = useMemo(() => formularioDePedido(p).lineas, [p]);
  const avisando = (hacer: () => Promise<unknown>) => () => void hacer().catch((e: Error) => toast(e.message, "err"));
  const reabrir = () => riesgo.ejecutar((cabeceras) => api.post<PedidoVenta>(`/pedidos-venta/${p.id}/reabrir`, {}, cabeceras), (r) => { onCambio(r); toast("Pendiente de entregar de nuevo.", "ok"); });
  const imprimir = (consulta = "") => descargarListado(`/pedidos-venta/${p.id}/pdf${consulta}`, `Pedido-${p.numeroCompleto.replace(/\//g, "-")}.pdf`);

  const falta = porServir(p);
  const entregado = conEntregas(p);
  const situacion = situacionDe(p);
  const otrosPagadores = avisoOtrosPagadores(form.lineas, documentos, form.facturarAId);
  const centro = maestros.centros.find((c) => c.id === p.centroCosteId);
  const carga = cambiado ? "" : textoCarga(p.carga, cantidad);
  const reservado = p.lineas.reduce((t, l) => t + (l.reservado ?? 0), 0);
  const suyos: [string, ReactNode][] = [
    ...(edita ? [] : [
      ["Cliente", <Enlace a={`/clientes/${p.clienteId}`}>{p.clienteNombre}</Enlace>], ["Facturar a", p.facturarAId && <Enlace a={`/clientes/${p.facturarAId}`}>{p.facturarANombre}</Enlace>],
      ["Fecha", fecha(p.fecha)], ["Fecha de entrega", p.fechaEntrega && fecha(p.fechaEntrega)], ["Pedido del cliente", p.referencia], ["Solicitado por", p.solicitadoPor], ["Vía de recepción", nombreVia(p.via)],
      ["Almacén", p.almacenId && <Enlace a={`/almacenes/${p.almacenId}`}>{p.almacenNombre ?? "Almacén"}</Enlace>], ["Comercial", p.comercialNombre], ["Forma de pago", p.formaPagoNombre ?? p.formaPagoCliente], ["Divisa", textoMoneda(p)],
      ["Centro de coste", centro && textoCentro(centro)],
    ] as [string, ReactNode][]),
    ["Idioma", nombreDeIdioma(p.idioma).toLowerCase()], ["Carga", carga],
  ];

  const leidas = (
    <LineasLeidas titulo="Líneas" lineas={p.lineas} cargos={p.cargos} totales={p.totales}
      avance={[...(entregado ? [{ titulo: "Servido", valor: (l: LineaPedido) => l.cantidadServida }] : []), { titulo: "Facturado", valor: (l) => l.cantidadFacturada }]}
      nota={(l) => !!l.cantidadAnulada && <span className="dato-menor">Pendiente cerrado: {cantidad(l.cantidadAnulada)}{l.motivoAnulada && `: ${l.motivoAnulada}`}</span>} />
  );
  const principal = !edita ? undefined
    : p.estado === "Borrador" ? { texto: "Confirmar pedido", onHacer: async () => { await guardar(true); } }
    : falta && ir ? { texto: entregado ? "Entregar pendiente" : "Entregar", onHacer: entregar }
    : p.hayQueFacturar ? { texto: "Facturar", onHacer: facturar } : undefined;
  return (
    <ContextoMoneda.Provider value={edita ? moneda : monedaDe(p)}>
      <Ficha titulo={`Pedido ${p.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => { if (edita) await guardar(); }} principal={principal}
        subtitulo={<><span>{p.clienteNombre}</span><span>· {fecha(p.fecha)}</span><span className={`pill ${situacion.clase}`}>{situacion.nombre}</span>{p.urgente && <span className="pill err">Urgente</span>}</>}
        acciones={
          <>
            {puede && p.puedeCambiarse && !entregado && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("cancelar")}>Cancelar pedido</button>}
            {edita && falta && cerrados && <button type="button" className="btn small terciario" onClick={() => setDialogo("servido")}>Cerrar pendiente</button>}
            {puede && p.estado !== "Cancelado" && p.lineas.some((l) => !!l.cantidadAnulada) && <button type="button" className="btn small terciario" onClick={avisando(reabrir)}>Volver a abrir</button>}
            {puede && ir && <button type="button" className="btn small terciario" onClick={() => ir(`/pedidos-venta/nuevo?copia=${p.id}`)}>Repetir</button>}
            {p.estado !== "Cancelado" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>Enviar</button>}
            {nombreDeIdioma(p.idioma) && <button type="button" className="btn small terciario" onClick={avisando(() => imprimir(EN_ESPANOL))}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={avisando(() => imprimir())}>Imprimir</button>
            <OtrosDisenos tipo="PedidoVenta" onElegir={(diseno) => avisando(() => imprimir(`?diseno=${diseno}`))()} />
            {edita && p.hayQueFacturar && principal?.texto !== "Facturar" && <button type="button" className="btn small secondary" onClick={avisando(facturar)}>{entregado ? "Facturar entregas" : "Facturar"}</button>}
          </>
        }
        pestanas={[
          {
            id: "pedido", titulo: "Pedido",
            contenido: (
              <>
                {p.estado === "Cancelado" && <p className="aviso error" role="note">Este pedido está cancelado.</p>}
                {/* Con algo ya entregado, no cambia a quién se factura. */}
                {edita && <ClienteDocumento cliente={{ id: p.clienteId, nombre: p.clienteNombre, codigo: cliente?.codigo }} pagador={pagador} onPagador={cerrados ? undefined : cambiarPagador} />}
                <DatosDocumento datos={suyos} />
                {edita && <CamposPedido form={form} poner={poner} maestros={maestros} formaPagoCliente={pagador.formaPago} personas={personas} suAlmacen={p.almacenId ?? ""} fechaFija={cerrados}
                  divisa={{ moneda, cambiar: cambiarDivisa, fija: cerrados || form.lineas.some((l) => l.origen) }} />}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita && otrosPagadores && <p className="aviso" role="note">{otrosPagadores}</p>}
                {edita ? (
                  <LineasVenta documento="pedido" lineas={form.lineas} onCambio={setLineas} clienteId={p.clienteId} facturarAId={aQuienSeFactura(form.facturarAId)} fecha={form.fecha} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen}
                    conRecargo={pagador.conRecargo} pedidas={p.lineas} cargos={cargos} cargosCerrados={cerrados ? p.cargos ?? [] : undefined} onRecuperar={avisando(recuperar)} textoRecuperar="Recuperar de sus presupuestos" />
                ) : <>{leidas}<TotalesLeidos totales={p.totales} lineas={p.lineas} cargos={p.cargos} enLaFactura={cargos.enLaFactura} /></>}
                {falta && !cambiado && reservado > 0 && ir && <p className="nota-totales">Con mercancía reservada. <Enlace a={`/reservas?texto=${encodeURIComponent(p.numeroCompleto)}`}>Ver reservas</Enlace></p>}
                {p.mencionPlastico && <p className="mencion-documento">{p.mencionPlastico}</p>}
              </>
            ),
          },
          {
            id: "envio", titulo: "Envío",
            contenido: edita ? <CamposEnvio form={form} poner={poner} maestros={maestros} direcciones={direcciones ?? []} /> : <DatosDocumento datos={[
              ["Dirección de envío", p.direccionEnvio], ["Transportista", p.transportistaNombre && (p.transportistaId ? <Enlace a={`/transportistas/${p.transportistaId}`}>{p.transportistaNombre}</Enlace> : p.transportistaNombre)],
              ["Portes", p.portes !== "NoAplica" && PORTES.find((x) => x.valor === p.portes)?.nombre], ["Incoterm", nombreIncoterm(p.incoterm ?? null)],
            ]} />,
          },
          { id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo="Pedido" id={p.id} version={`${p.situacion}${p.facturaIds?.length ?? 0}`} /> },
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? (
              <CamposNotas form={form} poner={poner} salen="en el pedido, en su albarán y en su factura" />
            ) : p.observaciones || p.notasInternas ? (
              <>
                {p.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{p.observaciones}</p></>}
                {p.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{p.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
        ]} />
      {dialogo === "cancelar" && (
        <Confirmacion titulo={`Cancelar ${p.numeroCompleto}`} textoAceptar="Cancelar pedido" peligro onCancelar={() => setDialogo(null)}
          onAceptar={async () => { onCambio(await api.post<PedidoVenta>(`/pedidos-venta/${p.id}/cancelar`, {})); setDialogo(null); toast("Pedido cancelado.", "ok"); }}>
          Se cancelan las cantidades pendientes y se liberan las reservas.{p.presupuestos?.length ? ` Las líneas ${p.presupuestos.length === 1 ? `del presupuesto ${p.presupuestos[0].numero}` : "de sus presupuestos"} vuelven a estar pendientes.` : ""} Esta acción no se puede deshacer.
        </Confirmacion>
      )}
      {dialogo === "recuperar" && (
        <RecuperarLineas para="pedido" documentos={documentos} puestas={form.lineas} guardadas={guardadas} divisa={form.divisa} onCerrar={() => setDialogo(null)}
          onRecuperar={(nuevas) => { enLaDeSusDocumentos(documentos, nuevas, { form, poner, cambiarDivisa }); setLineas((antes) => conRecuperadas(antes, nuevas)); setDialogo(null); }} />
      )}
      {dialogo === "servido" && <DarPorServido pedido={p} onCerrar={() => setDialogo(null)} onHecho={(r) => { onCambio(r); setDialogo(null); toast("Cantidades pendientes canceladas.", "ok"); }} />}
      {dialogo === "enviar" && <EnviarDocumento que={`el pedido ${p.numeroCompleto}`} ruta={`/pedidos-venta/${p.id}`} idioma={p.idioma} onCerrar={() => setDialogo(null)} />}
      {riesgo.dialogo}
    </ContextoMoneda.Provider>
  );
}
