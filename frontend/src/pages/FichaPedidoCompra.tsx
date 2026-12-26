import { useCallback, useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { pestanaAdjuntos } from "../components/AdjuntosDeCompra";
import { AlbaranesDePedido } from "../components/AlbaranesDePedido";
import { AvisoAprobacion, pestanaAprobacion } from "../components/Aprobacion";
import { Confirmacion } from "../components/BajaTercero";
import { CamposEntregaCompra, CamposPedidoCompra, ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposNotas, nombreIncoterm } from "../components/CabeceraVenta";
import { CerrarPendienteCompra } from "../components/DarPorServido";
import { usePersonas } from "../components/DatosPedido";
import { DatosDocumento } from "../components/DocumentoLeido";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { ErrorFicha, Ficha } from "../components/Ficha";
import { GastosDeCompra } from "../components/GastosDeCompra";
import { CompraLeida, LineasCompra } from "../components/LineasCompra";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { PedidoCompraEnviado } from "../components/PedidoCompraEnviado";
import { RecibirPedidoCompra } from "../components/RecibirPedidoCompra";
import { NINGUNO } from "../lib/cabeceraVenta";
import type { CargoEscrito } from "../lib/cargosVenta";
import { textoCentro } from "../lib/centrosCoste";
import { useAprobaciones } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { PORTES_COMPRA } from "../lib/comercioExterior";
import { useConceptosCompra, useConceptosDeArticulos } from "../lib/conceptosCompra";
import type { EtiquetaPedida } from "../lib/etiquetas";
import { fecha, fechaHora } from "../lib/format";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { useImpuestos } from "../lib/impuestos";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, monedaDe, textoMoneda, useMonedaDeVenta } from "../lib/moneda";
import {
  conRecepciones, cuerpoDeCompra, faltaEnCompra, formularioDeCompra, lineasPorCalcular, nombreViaEnvio, porRecibir, situacionDeCompra, type FormularioPedidoCompra, type LineaForm, type Pedido,
} from "../lib/pedidosCompra";
import { useEmpresaEnRecargo, useTiposIvaEmpresa } from "../lib/regimenIva";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Un pedido de compra: qué se le pide al proveedor, cuándo llega, qué ha llegado ya y qué se ha facturado. Mientras quede algo por facturar se puede cambiar. */
export function FichaPedidoCompra({ id, onCerrar, onCambio }: Props) {
  const [pedido, setPedido] = useState<Pedido | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<Pedido>(`/compras/pedidos/${id}`).then(setPedido), [id]);
  useEffect(() => {
    let vigente = true;
    api.get<Pedido>(`/compras/pedidos/${id}`).then((p) => vigente && setPedido(p)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  if (!pedido) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Pedido de compra" pestanas={[{ id: "pedido", titulo: "Pedido", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Abierto pedido={pedido} onCerrar={onCerrar} onCambio={(p) => { if (p) setPedido(p); else void leer(); onCambio(); }} />;
}

/** Lo escrito, para saber si ha cambiado algo. Lo que aún no se puede guardar también es un cambio. */
function escrito(form: FormularioPedidoCompra): string {
  try {
    return JSON.stringify(cuerpoDeCompra(form));
  } catch {
    return "";
  }
}

function Abierto({ pedido: p, onCerrar, onCambio }: { pedido: Pedido; onCerrar: () => void; onCambio: (cambiado?: Pedido) => void }) {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("compra.gestionar");
  const edita = puede && !!p.puedeCambiarse;
  const [form, setForm] = useState<FormularioPedidoCompra>(() => formularioDeCompra(p));
  const [dialogo, setDialogo] = useState<"cancelar" | "cerrar" | "enviar" | "enviado" | "recibir" | "reclamar" | null>(null);
  const [etiquetar, setEtiquetar] = useState<EtiquetaPedida[]>([]);
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  const maestros = useMaestrosCompra(puede);
  const { impuestos } = useImpuestos(edita);
  const tipos = useTiposIvaEmpresa(edita);
  const conRecargo = useEmpresaEnRecargo(edita);
  const personas = usePersonas(edita ? proveedor?.sujetoId : null);
  useEffect(() => {
    if (!edita || !p.proveedorId) return;
    api.get<Proveedor>(`/proveedores/${p.proveedorId}`).then((x) => setProveedor(x ?? null)).catch(() => undefined);
  }, [p.proveedorId, edita]);
  useEffect(() => setForm(formularioDeCompra(p)), [p]);

  // Con algo ya recibido, facturado o cerrado no cambian ni el día ni la moneda.
  const fijo = !!p.conMovimiento;
  const moneda = useMonedaDeVenta(form, form.fecha, p);
  const poner = (cambio: Partial<FormularioPedidoCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaForm[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const [setConceptos] = useState(() => (cambio: (antes: CargoEscrito[]) => CargoEscrito[]) => setForm((f) => ({ ...f, conceptos: cambio(f.conceptos) })));
  const conceptos = useConceptosCompra({
    lista: edita ? form.conceptos : [], cambiar: setConceptos, documentoId: p.id, proveedorId: p.proveedorId, lineas: lineasPorCalcular(form.lineas), fecha: form.fecha, moneda, conMovimiento: fijo,
  });
  const conLosDeArticulos = useConceptosDeArticulos({ quien: edita && !fijo ? p.proveedorId ?? NINGUNO : "", lineas: form.lineas, moneda, cambiar: setConceptos });
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos, poner, moneda, fecha: form.fecha, guardada: p });
  const guardado = useMemo(() => escrito(formularioDeCompra(p)), [p]);
  const cambiado = edita && escrito(form) !== guardado;

  async function guardar(confirmar = false): Promise<Pedido> {
    const falta = faltaEnCompra(form.lineas);
    if (falta) throw new ErrorFicha(falta, "pedido");
    const cuerpo = cuerpoDeCompra(form);
    const g = await api.put<Pedido>(`/compras/pedidos/${p.id}`, { ...cuerpo, conceptos: conLosDeArticulos(cuerpo.conceptos), confirmar });
    onCambio(g);
    toast(confirmar ? (g.estado === "PendienteAprobacion" ? "Pedido pendiente de aprobación." : "Pedido confirmado.") : "Pedido guardado.", "ok");
    return g;
  }
  /** Lo que se ha escrito se guarda antes de seguir. */
  const conLoEscrito = (cual: "recibir" | "enviar" | "cerrar" | "reclamar") => async () => {
    if (cambiado) await guardar();
    setDialogo(cual);
  };
  const avisando = (hacer: () => Promise<unknown>) => () => void hacer().catch((e: Error) => toast(e.message, "err"));
  const reabrir = async () => { onCambio(await api.post<Pedido>(`/compras/pedidos/${p.id}/reabrir`, {})); toast("Pendiente de recibir de nuevo.", "ok"); };
  const sinEnviar = async () => { onCambio(await api.del<Pedido>(`/compras/pedidos/${p.id}/marcar-enviado`)); toast("Envío anulado.", "ok"); };
  /** Un albarán completo, con su transporte, sus precios y lo que llegue sin pedido. */
  const albaranar = async () => {
    if (cambiado) await guardar();
    ir?.(`/albaranes-compra/nuevo?pedidos=${p.id}`);
  };
  /** Su factura, con lo recibido y aún sin facturar o, sin recepciones, con el pedido entero. */
  const facturar = async () => {
    if (cambiado) await guardar();
    ir?.(`/facturas-compra/nuevo?pedidos=${p.id}`);
  };
  const imprimir = async (consulta = "") => {
    if (cambiado) await guardar();
    await descargarListado(`/compras/pedidos/${p.id}/pdf${consulta}`, `Pedido-${p.numeroCompleto.replace(/\//g, "-")}.pdf`);
  };

  const aprobaciones = useAprobaciones("Pedido", p.id, p);
  const enCurso = !["Borrador", "PendienteAprobacion", "Cancelado"].includes(p.estado);
  const falta = porRecibir(p);
  const recibido = conRecepciones(p);
  const gastos = p.gastoIds ?? [];
  const situacion = situacionDeCompra(p);
  const nombre = p.proveedorTexto || "Proveedor";
  const centro = maestros.centros.find((c) => c.id === p.centroCosteId);
  const seFactura = !!p.hayQueFacturar && !!ir && sesion.tienePermiso("gasto.gestionar");
  const puedeCancelarse = puede && p.estado !== "Cancelado" && p.estado !== "Facturado" && !p.lineas.some((l) => l.cantidadRecibida > 0 || l.cantidadFacturada > 0);
  const datos: [string, ReactNode][] = [
    ...(edita ? [] : [
      ["Proveedor", p.proveedorId ? <Enlace a={`/proveedores/${p.proveedorId}`}>{nombre}</Enlace> : nombre], ["Fecha", fecha(p.fecha)], ["Fecha de entrega", p.fechaPrevista && fecha(p.fechaPrevista)], ["Referencia del proveedor", p.referencia],
      ["A la atención de", p.atencionDe], ["Comprador", p.compradorNombre], ["Almacén", p.almacenId && <Enlace a={`/almacenes/${p.almacenId}`}>{p.almacenNombre ?? "Almacén"}</Enlace>],
      ["Forma de pago", p.formaPagoNombre ?? p.formaPagoProveedor], ["Divisa", textoMoneda(p, "el proveedor")], ["Centro de coste", centro && textoCentro(centro)],
    ] as [string, ReactNode][]),
    [p.solicitudes && p.solicitudes.length > 1 ? "Solicitudes de compra" : "Solicitud de compra", !!p.solicitudes?.length && <DocumentosEnlazados documentos={p.solicitudes.map((s) => ({ id: s.id, numero: s.numeroCompleto }))} base="/solicitudes-compra" />],
    ["Petición de oferta", !!p.peticionesOferta?.length && <DocumentosEnlazados documentos={p.peticionesOferta.map((s) => ({ id: s.id, numero: s.numeroCompleto }))} base="/peticiones-oferta" />],
    ["Idioma", nombreDeIdioma(p.idioma).toLowerCase()], ["Enviado", p.enviadoEn && <>{fechaHora(p.enviadoEn)}{p.cambiadoTrasEnviar && <> <span className="pill warn">Modificado tras el envío</span></>}{puede && enCurso && <> <button type="button" className="enlace" onClick={avisando(sinEnviar)}>Anular envío</button></>}</>],
    ["Medio de envío", p.enviadoEn && [nombreViaEnvio(p.enviadoPor), p.enviadoA].filter(Boolean).join(" · ")], ["Entrega reclamada", p.reclamadoEn && fechaHora(p.reclamadoEn)],
  ];

  const principal = !puede ? undefined
    : edita && p.estado === "Borrador" ? { texto: "Confirmar pedido", onHacer: async () => { await guardar(true); } }
    : falta ? { texto: recibido ? "Recibir pendiente" : "Recibir", onHacer: conLoEscrito("recibir") }
    : seFactura ? { texto: "Facturar", onHacer: facturar } : undefined;
  const minimo = p.estado === "Borrador" && proveedor?.pedidoMinimo && (proveedor.divisa || "EUR") === form.divisa ? proveedor.pedidoMinimo : null;
  return (
    <ContextoMoneda.Provider value={edita ? moneda : monedaDe(p)}>
      <Ficha titulo={`Pedido de compra ${p.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => { if (edita) await guardar(); }} principal={principal}
        subtitulo={<><span>{nombre}</span><span>· {fecha(p.fecha)}</span><span className={`pill ${situacion.clase}`}>{situacion.nombre}</span></>}
        acciones={
          <>
            {puedeCancelarse && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("cancelar")}>Cancelar pedido</button>}
            {puede && falta && !puedeCancelarse && <button type="button" className="btn small terciario" onClick={avisando(conLoEscrito("cerrar"))}>Cerrar pendiente</button>}
            {puede && enCurso && p.lineas.some((l) => !!l.cantidadAnulada) && <button type="button" className="btn small terciario" onClick={avisando(reabrir)}>Volver a abrir</button>}
            {puede && ir && falta && p.proveedorId && <button type="button" className="btn small terciario" onClick={avisando(albaranar)}>Nuevo albarán</button>}
            {puede && ir && <button type="button" className="btn small terciario" onClick={() => ir(`/pedidos-compra/nuevo?copia=${p.id}`)}>Repetir</button>}
            {puede && enCurso && <button type="button" className="btn small terciario" onClick={avisando(conLoEscrito("enviar"))}>Enviar</button>}
            {puede && falta && p.enviadoEn && <button type="button" className="btn small terciario" onClick={avisando(conLoEscrito("reclamar"))}>Reclamar entrega</button>}
            {nombreDeIdioma(p.idioma) && <button type="button" className="btn small terciario" onClick={avisando(() => imprimir(EN_ESPANOL))}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={avisando(() => imprimir())}>Imprimir</button>
            <OtrosDisenos tipo="PedidoCompra" onElegir={(diseno) => avisando(() => imprimir(`?diseno=${diseno}`))()} />
            {seFactura && principal?.texto !== "Facturar" && <button type="button" className="btn small secondary" onClick={avisando(facturar)}>{recibido ? "Facturar recepciones" : "Facturar"}</button>}
          </>
        }
        pestanas={[
          {
            id: "pedido", titulo: "Pedido",
            contenido: (
              <>
                {p.estado === "Cancelado" && <p className="aviso error" role="note">Este pedido está cancelado.</p>}
                {p.estado === "PendienteAprobacion" && (
                  <AvisoAprobacion solicitudes={aprobaciones} onResuelta={() => onCambio()}>Por su importe requiere aprobación antes de enviarlo.</AvisoAprobacion>
                )}
                {edita && <ProveedorDocumento proveedor={{ id: p.proveedorId, nombre, codigo: proveedor?.codigo }} />}
                <DatosDocumento datos={datos} />
                {edita && <CamposPedidoCompra form={form} poner={poner} maestros={maestros} guardado={p} formaPagoProveedor={p.formaPagoProveedor} personas={personas} fechaFija={fijo} divisa={{ moneda, cambiar: cambiarDivisa, fija: fijo }} />}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita ? (
                  <LineasCompra lineas={form.lineas} onCambio={setLineas} proveedorId={p.proveedorId ?? ""} fecha={form.fecha} almacenes={maestros.almacenes} iva={{ proveedor, tipos, impuestos }} conRecargo={conRecargo} minimo={minimo} conceptos={conceptos} />
                ) : <CompraLeida pedido={p} />}
              </>
            ),
          },
          {
            id: "entrega", titulo: "Entrega",
            contenido: edita ? <CamposEntregaCompra form={form} poner={poner} maestros={maestros} guardado={p} /> : <DatosDocumento datos={[
              ["Dirección de entrega", p.direccionEntrega || (p.almacenNombre && `Según almacén · ${p.almacenNombre}`)],
              ["Transportista", p.transportistaNombre && (p.transportistaId ? <Enlace a={`/transportistas/${p.transportistaId}`}>{p.transportistaNombre}</Enlace> : p.transportistaNombre)],
              ["Portes", p.portes !== "NoAplica" && PORTES_COMPRA.find((x) => x.valor === p.portes)?.nombre], ["Incoterm", nombreIncoterm(p.incoterm ?? null)],
            ]} />,
          },
          {
            id: "documentos", titulo: "Recepciones y facturas",
            contenido: recibido || gastos.length > 0 ? (
              <>
                {recibido && <AlbaranesDePedido pedidoId={p.id} version={p.lineas.map((l) => l.cantidadRecibida).join()} />}
                <GastosDeCompra ids={gastos} />
              </>
            ) : <p className="vacio-ficha">Sin recepciones ni facturas.</p>,
          },
          ...pestanaAprobacion(aprobaciones),
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? <CamposNotas form={form} poner={poner} salen="en el pedido" /> : p.observaciones || p.notasInternas ? (
              <>
                {p.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{p.observaciones}</p></>}
                {p.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{p.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
          pestanaAdjuntos(`pedidos/${p.id}`, puede),
        ]} />
      {dialogo === "cancelar" && (
        <Confirmacion titulo={`Cancelar ${p.numeroCompleto}`} textoAceptar="Cancelar pedido" peligro onCancelar={() => setDialogo(null)}
          onAceptar={async () => { onCambio(await api.post<Pedido>(`/compras/pedidos/${p.id}/cancelar`)); setDialogo(null); toast("Pedido cancelado.", "ok"); }}>
          Las cantidades dejan de estar pendientes de recibir.{p.enviadoEn && " El pedido ya se envió al proveedor: la cancelación no se le comunica."} Esta acción no se puede deshacer.
        </Confirmacion>
      )}
      {dialogo === "cerrar" && <CerrarPendienteCompra pedido={p} onCerrar={() => setDialogo(null)} onHecho={(r) => { onCambio(r); setDialogo(null); toast("Pendiente cerrado.", "ok"); }} />}
      {dialogo === "reclamar" && (
        <EnviarDocumento que={`el pedido ${p.numeroCompleto}`} ruta={`/compras/pedidos/${p.id}`} idioma={p.idioma} de="del proveedor" onCerrar={() => setDialogo(null)} onEnviado={() => onCambio()}
          accion={{ ruta: "reclamar", titulo: `Reclamar entrega del pedido ${p.numeroCompleto}`, boton: "Reclamar" }} />
      )}
      {dialogo === "enviar" && <EnviarDocumento que={`el pedido ${p.numeroCompleto}`} ruta={`/compras/pedidos/${p.id}`} idioma={p.idioma} de="del proveedor" onCerrar={() => setDialogo(null)} onEnviado={() => onCambio()}
        otra={{ texto: "Registrar envío por otro medio", titulo: "Sin envío de correo", onHacer: async () => setDialogo("enviado") }} />}
      {dialogo === "enviado" && <PedidoCompraEnviado pedido={p} onCerrar={() => setDialogo(null)} onHecho={(r) => { onCambio(r); setDialogo(null); toast("Envío registrado.", "ok"); }} />}
      {dialogo === "recibir" && (
        <RecibirPedidoCompra pedido={p} almacenes={maestros.almacenes} onCerrar={() => setDialogo(null)}
          onRecibido={(avisos, etiquetas) => { setDialogo(null); setEtiquetar(etiquetas); onCambio(); if (avisos.length) toast(avisos.join(" "), "err"); else toast("Mercancía recibida.", "ok"); }} />
      )}
      {etiquetar.length > 0 && <EtiquetasArticulos ids={[...new Set(etiquetar.map((e) => e.productoId))]} pedidas={etiquetar} onCerrar={() => setEtiquetar([])} />}
    </ContextoMoneda.Provider>
  );
}
