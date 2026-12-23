import { useCallback, useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { CamposNotas, nombreIncoterm, useMaestrosVenta } from "../components/CabeceraVenta";
import { EnLaFactura, FilasAparte, ResumenCargos } from "../components/CargosDocumento";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { DarPorServido } from "../components/DarPorServido";
import { CamposEnvioPedido, CamposPedido, usePersonas } from "../components/DatosPedido";
import { DescripcionLinea } from "../components/DescripcionLinea";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { TotalDocumento } from "../components/EditorLineasVenta";
import { Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { facturasEmitidas, type FacturaHecha } from "../components/FacturarAlbaranes";
import { ErrorFicha, Ficha } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { cargoEscrito, cuerpoCargo, useCargosDocumento } from "../lib/cargosVenta";
import { textoCentro } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { PORTES } from "../lib/comercioExterior";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { etiquetaCorta, nombreImpuesto, useImpuestos } from "../lib/impuestos";
import { ivaDeLinea, lineasPorCalcular, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { descargarListado } from "../lib/listadoTerceros";
import { conEntregas, cuerpoPedido, faltaEnPedido, formularioDePedido, nombreVia, porServir, situacionDe, textoCarga, type FormularioPedido, type PedidoVenta } from "../lib/pedidosVenta";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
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
  const [dialogo, setDialogo] = useState<"cancelar" | "servido" | "enviar" | null>(null);
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const maestros = useMaestrosVenta(edita);
  const { impuestos } = useImpuestos(edita);
  const tiposIva = useTiposIvaEmpresa(edita);
  const ivaRegimen = useMemo(() => ivaDelRegimen(cliente?.regimenIva, tiposIva), [cliente, tiposIva]);
  const direcciones = useDireccionesEnvio(edita ? cliente?.sujetoId : null);
  const personas = usePersonas(edita ? cliente?.sujetoId : null);
  useEffect(() => {
    if (!edita) return;
    api.get<Cliente>(`/clientes/${p.clienteId}`).then((c) => setCliente(c ?? null)).catch(() => undefined);
  }, [p.clienteId, edita]);

  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  // Con algo ya entregado, los cargos y abonos no se reparten de nuevo.
  const cerrados = !!p.conMovimiento;
  const cargos = useCargosDocumento({ clienteId: p.puedeCambiarse ? p.clienteId : "", lineas: edita ? lineasPorCalcular(form.lineas, suIva) : [], fecha: form.fecha, repartidos: cerrados });
  const { empezar } = cargos;
  useEffect(() => {
    setForm(formularioDePedido(p));
    empezar(p.clienteId, p.cargos);
  }, [p, empezar]);

  const poner = (cambio: Partial<FormularioPedido>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const cuerpo = () => ({ ...cuerpoPedido(form, suIva), cargos: cerrados ? null : cargos.cuerpo().cargos });
  const guardado = () => ({ ...cuerpoPedido(formularioDePedido(p), suIva), cargos: cerrados ? null : (p.cargos ?? []).map((c) => cuerpoCargo(cargoEscrito(c))) });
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
  const avisando = (hacer: () => Promise<unknown>) => () => void hacer().catch((e: Error) => toast(e.message, "err"));
  const reabrir = () => riesgo.ejecutar((cabeceras) => api.post<PedidoVenta>(`/pedidos-venta/${p.id}/reabrir`, {}, cabeceras), (r) => { onCambio(r); toast("Vuelve a estar por entregar.", "ok"); });
  const imprimir = () => descargarListado(`/pedidos-venta/${p.id}/pdf`, `Pedido-${p.numeroCompleto.replace(/\//g, "-")}.pdf`);

  const falta = porServir(p);
  const entregado = conEntregas(p);
  const situacion = situacionDe(p);
  const centro = maestros.centros.find((c) => c.id === p.centroCosteId);
  const lista = (datos: [string, ReactNode][]) => <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>;
  const carga = cambiado ? "" : textoCarga(p.carga, cantidad);
  const reservado = p.lineas.reduce((t, l) => t + (l.reservado ?? 0), 0);
  const suyos: [string, ReactNode][] = [
    ["Cliente", <Enlace a={`/clientes/${p.clienteId}`}>{p.clienteNombre}</Enlace>],
    ...(edita ? [] : [
      ["Fecha", fecha(p.fecha)], ["Fecha de entrega", p.fechaEntrega && fecha(p.fechaEntrega)], ["Su número de pedido", p.referencia], ["Solicitado por", p.solicitadoPor], ["Ha llegado por", nombreVia(p.via)],
      ["Almacén", p.almacenId && <Enlace a={`/almacenes/${p.almacenId}`}>{p.almacenNombre ?? "Almacén"}</Enlace>], ["Comercial", p.comercialNombre], ["Forma de pago", p.formaPagoNombre ?? p.formaPagoCliente],
      ["Centro de coste", centro && textoCentro(centro)],
    ] as [string, ReactNode][]),
    ["Lleva", carga],
  ];

  const tipoDe = (codigo: string) => {
    const d = p.totales?.desglose.find((x) => x.codigoIva === codigo);
    return d ? etiquetaCorta({ codigo, porcentaje: d.porcentaje }) : codigo;
  };
  const leidas = (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Lo que se pidió">
        <thead>
          <tr><th>Artículo</th><th className="num">Cantidad</th>{entregado && <th className="num">Servido</th>}<th className="num">Facturado</th><th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(p.lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th></tr>
        </thead>
        <tbody>
          {p.lineas.map((l) => (
            <tr key={l.id}>
              <td data-titulo="Artículo">
                <div>
                  <DescripcionLinea linea={l} a={l.productoId ? `/productos/${l.productoId}` : null} />
                  {!!l.cantidadAnulada && <span className="dato-menor">Ya no se {l.cantidadAnulada === 1 ? "entrega" : "entregan"} {cantidad(l.cantidadAnulada)}{l.motivoAnulada && `: ${l.motivoAnulada}`}</span>}
                </div>
              </td>
              <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
              {entregado && <td data-titulo="Servido" className="num">{l.cantidadServida ? cantidad(l.cantidadServida) : ""}</td>}
              <td data-titulo="Facturado" className="num">{l.cantidadFacturada ? cantidad(l.cantidadFacturada) : ""}</td>
              <td data-titulo="Precio" className="num">{eurPrecio(l.precioUnitario, 6)}</td>
              <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>
              <td data-titulo="Impuesto">{tipoDe(l.codigoIva)}</td>
              <td data-titulo="Base" className="num">{eur(l.base)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
  const t = p.totales;
  const totales = t && (
    <>
      <div className="totales-documento">
        <FilasAparte cargos={p.cargos} neto={p.lineas.reduce((suma, l) => suma + l.base, 0)} />
        <TotalDocumento etiqueta="Base imponible" valor={eur(t.base)} />
        {t.desglose.filter((d) => d.base !== 0 || t.desglose.length === 1).map((d) => <TotalDocumento key={d.codigoIva} etiqueta={`${nombreImpuesto([d.codigoIva])} ${cantidad(d.porcentaje)} %${t.desglose.length > 1 ? ` de ${eur(d.base)}` : ""}`} valor={eur(d.cuota)} />)}
        {t.recargo !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={eur(t.recargo)} />}
        <TotalDocumento etiqueta="Total" valor={eur(t.total)} fuerte />
      </div>
      <ResumenCargos cargos={p.cargos} />
      <EnLaFactura cargos={cargos.enLaFactura} />
    </>
  );

  const principal = !edita ? undefined
    : p.estado === "Borrador" ? { texto: "Confirmar pedido", onHacer: async () => { await guardar(true); } }
    : falta && ir ? { texto: entregado ? "Entregar lo que falta" : "Entregar", onHacer: entregar }
    : p.hayQueFacturar ? { texto: "Facturar", onHacer: facturar } : undefined;
  return (
    <>
      <Ficha titulo={`Pedido ${p.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => { if (edita) await guardar(); }} principal={principal}
        subtitulo={<><span>{p.clienteNombre}</span><span>· {fecha(p.fecha)}</span><span className={`pill ${situacion.clase}`}>{situacion.nombre}</span>{p.urgente && <span className="pill err">Urgente</span>}</>}
        acciones={
          <>
            {puede && p.puedeCambiarse && !entregado && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("cancelar")}>Cancelar pedido</button>}
            {edita && falta && cerrados && <button type="button" className="btn small terciario" onClick={() => setDialogo("servido")}>Dar por servido</button>}
            {puede && p.estado !== "Cancelado" && p.lineas.some((l) => !!l.cantidadAnulada) && <button type="button" className="btn small terciario" onClick={avisando(reabrir)}>Volver a abrir</button>}
            {puede && ir && <button type="button" className="btn small terciario" onClick={() => ir(`/pedidos-venta/nuevo?copia=${p.id}`)}>Repetir</button>}
            {p.estado !== "Cancelado" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>Enviar</button>}
            <button type="button" className="btn small secondary" onClick={avisando(imprimir)}>Imprimir</button>
            {edita && p.hayQueFacturar && principal?.texto !== "Facturar" && <button type="button" className="btn small secondary" onClick={avisando(facturar)}>{entregado ? "Facturar lo entregado" : "Facturar"}</button>}
          </>
        }
        pestanas={[
          {
            id: "pedido", titulo: "Pedido",
            contenido: (
              <>
                {p.estado === "Cancelado" && <p className="aviso error" role="note">Este pedido está cancelado.</p>}
                {lista(suyos)}
                {edita && <CamposPedido form={form} poner={poner} maestros={maestros} formaPagoCliente={p.formaPagoCliente} personas={personas} suAlmacen={p.almacenId ?? ""} fechaFija={cerrados} />}
                <h3 className="seccion-ficha">Lo que se {p.estado === "Cancelado" ? "pidió" : "pide"}</h3>
                {edita ? (
                  <LineasVenta documento="pedido" lineas={form.lineas} onCambio={setLineas} clienteId={p.clienteId} fecha={form.fecha} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen}
                    conRecargo={!!cliente?.recargoEquivalencia} pedidas={p.lineas} cargos={cargos} cargosCerrados={cerrados ? p.cargos ?? [] : undefined} />
                ) : <>{leidas}{totales}</>}
                {falta && !cambiado && reservado > 0 && ir && <p className="nota-totales">Tiene mercancía reservada en el almacén. <Enlace a={`/reservas?texto=${encodeURIComponent(p.numeroCompleto)}`}>Ver sus reservas</Enlace></p>}
                {p.mencionPlastico && <p className="mencion-documento">{p.mencionPlastico}</p>}
              </>
            ),
          },
          {
            id: "envio", titulo: "Envío",
            contenido: edita ? <CamposEnvioPedido form={form} poner={poner} maestros={maestros} direcciones={direcciones ?? []} /> : lista([
              ["Dirección de envío", p.direccionEnvio], ["Transportista", p.transportistaNombre && (p.transportistaId ? <Enlace a={`/transportistas/${p.transportistaId}`}>{p.transportistaNombre}</Enlace> : p.transportistaNombre)],
              ["Portes", p.portes !== "NoAplica" && PORTES.find((x) => x.valor === p.portes)?.nombre], ["Incoterm", nombreIncoterm(p.incoterm ?? null)],
            ]),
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
          Deja de estar por entregar y se suelta lo que tenga reservado.{p.presupuestoOrigenId && !p.facturaIds?.length ? " Su presupuesto vuelve a estar abierto." : ""} No se puede deshacer.
        </Confirmacion>
      )}
      {dialogo === "servido" && <DarPorServido pedido={p} onCerrar={() => setDialogo(null)} onHecho={(r) => { onCambio(r); setDialogo(null); toast("Lo que faltaba ya no se espera.", "ok"); }} />}
      {dialogo === "enviar" && <EnviarDocumento que={`el pedido ${p.numeroCompleto}`} ruta={`/pedidos-venta/${p.id}`} onCerrar={() => setDialogo(null)} />}
      {riesgo.dialogo}
    </>
  );
}
