import { useCallback, useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { pestanaAdjuntos } from "../components/AdjuntosDeCompra";
import { ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CosteDeEntrada } from "../components/CosteDeEntrada";
import { CamposNotas, nombreIncoterm } from "../components/CabeceraVenta";
import { CamposAlbaranCompra, CamposTransporteCompra, datosInternacionales } from "../components/DatosAlbaranCompra";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { ErrorFicha, Ficha } from "../components/Ficha";
import { GastosDeCompra } from "../components/GastosDeCompra";
import { AlbaranCompraLeido, LineasAlbaranCompra } from "../components/LineasAlbaranCompra";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { RecuperarDePedidos } from "../components/RecuperarDePedidos";
import {
  conRecuperadas, cuerpoDeAlbaranCompra, cuerpoLineaAlbaran, ESTADOS_ALBARAN_COMPRA, etiquetasDeAlbaran, formularioDeAlbaranCompra, type AlbaranCompra, type ArticuloDe, type FormularioAlbaranCompra, type LineaAlbaranForm, type ParaAlbaranCompra,
} from "../lib/albaranesCompra";
import { NINGUNO } from "../lib/cabeceraVenta";
import type { CargoEscrito } from "../lib/cargosVenta";
import { textoCentro } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { PORTES_COMPRA } from "../lib/comercioExterior";
import { useConceptosCompra, useConceptosDeArticulos } from "../lib/conceptosCompra";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, monedaDe, textoMoneda, useMonedaDeVenta } from "../lib/moneda";
import { faltaEnCompra, lineasPorCalcular, useArticulosDeLineas } from "../lib/pedidosCompra";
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

/** Un albarán de compra: qué ha traído el proveedor, con sus lotes y a qué precio, de qué pedidos era y qué facturas lo cobran. Mientras quede algo por facturar se puede cambiar. */
export function FichaAlbaranCompra({ id, onCerrar, onCambio }: Props) {
  const [albaran, setAlbaran] = useState<AlbaranCompra | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<AlbaranCompra>(`/compras/albaranes/${id}`).then((a) => vigente && setAlbaran(a)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  if (!albaran) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Albarán de compra" pestanas={[{ id: "albaran", titulo: "Albarán", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Abierto albaran={albaran} onCerrar={onCerrar} onCambio={(a) => { setAlbaran(a); onCambio(); }} />;
}

/** Lo escrito, para saber si ha cambiado algo. Lo que aún no se puede guardar también es un cambio. */
function escrito(form: FormularioAlbaranCompra, articulo?: ArticuloDe): string {
  try {
    return JSON.stringify(cuerpoDeAlbaranCompra(form, articulo));
  } catch {
    return "";
  }
}

function Abierto({ albaran: a, onCerrar, onCambio }: { albaran: AlbaranCompra; onCerrar: () => void; onCambio: (cambiado: AlbaranCompra) => void }) {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("compra.gestionar");
  const edita = puede && !!a.puedeCambiarse;
  const facturado = !!a.conFactura;
  const [form, setForm] = useState<FormularioAlbaranCompra>(() => formularioDeAlbaranCompra(a));
  const [dialogo, setDialogo] = useState<"anular" | "cerrar" | "etiquetas" | null>(null);
  const [para, setPara] = useState<ParaAlbaranCompra | null>(null);
  const [guardarPrecios, setGuardarPrecios] = useState<boolean | null>(null);
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  const maestros = useMaestrosCompra(edita);
  const { impuestos } = useImpuestos(edita);
  const tipos = useTiposIvaEmpresa(edita);
  const conRecargo = useEmpresaEnRecargo(edita);
  useEffect(() => {
    if (!edita || !a.proveedorId) return;
    api.get<Proveedor>(`/proveedores/${a.proveedorId}`).then((x) => setProveedor(x ?? null)).catch(() => undefined);
  }, [a.proveedorId, edita]);
  useEffect(() => setForm(formularioDeAlbaranCompra(a)), [a]);

  const moneda = useMonedaDeVenta(form, form.fecha, a);
  const poner = (cambio: Partial<FormularioAlbaranCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaAlbaranForm[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const [setConceptos] = useState(() => (cambio: (antes: CargoEscrito[]) => CargoEscrito[]) => setForm((f) => ({ ...f, conceptos: cambio(f.conceptos) })));
  const articuloDe = useArticulosDeLineas(edita && !facturado ? form.lineas : []);
  const conPedidos = form.lineas.some((l) => l.dePedido || l.guardada?.lineaPedidoId);
  const conceptos = useConceptosCompra({
    de: "albaran", lista: edita ? form.conceptos : [], cambiar: setConceptos, documentoId: a.id, proveedorId: a.proveedorId, lineas: edita ? lineasPorCalcular(form.lineas, cuerpoLineaAlbaran) : [], fecha: form.fecha, moneda, siempre: true,
  });
  const conLosDeArticulos = useConceptosDeArticulos({ quien: edita && !facturado ? a.proveedorId ?? NINGUNO : "", lineas: form.lineas, moneda, cambiar: setConceptos });
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos, poner, moneda, fecha: form.fecha, guardada: a });
  const guardado = useMemo(() => escrito(formularioDeAlbaranCompra(a)), [a]);
  const cambiado = edita && escrito(form, articuloDe) !== guardado;

  async function guardar() {
    const falta = faltaEnCompra(form.lineas, "El albarán");
    if (falta) throw new ErrorFicha(falta, "albaran");
    const cuerpo = cuerpoDeAlbaranCompra(form, articuloDe);
    // Con algo facturado, los conceptos adicionales ya no cambian: no se mandan.
    onCambio(await api.put<AlbaranCompra>(`/compras/albaranes/${a.id}`, { ...cuerpo, conceptos: facturado ? null : conLosDeArticulos(cuerpo.conceptos), actualizarPrecios: guardarPrecios }));
    toast("Albarán guardado.", "ok");
  }
  const avisando = (hacer: () => Promise<unknown>) => () => void hacer().catch((e: Error) => toast(e.message, "err"));
  const hacer = (que: "anular" | "cerrar" | "reabrir", mensaje: string) => async (motivo?: string) => {
    onCambio(await api.post<AlbaranCompra>(`/compras/albaranes/${a.id}/${que}`, motivo ? { motivo } : {}));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const facturar = async () => {
    if (cambiado) await guardar();
    ir?.(`/facturas-compra/nuevo?albaranes=${a.id}`);
  };
  const imprimir = async (consulta = "") => {
    if (cambiado) await guardar();
    await descargarListado(`/compras/albaranes/${a.id}/pdf${consulta}`, `Albaran-${a.numeroCompleto.replace(/\//g, "-")}.pdf`);
  };
  const recuperar = useCallback(() => {
    api.get<ParaAlbaranCompra>(`/compras/albaranes/nuevo?proveedorId=${a.proveedorId}`).then(setPara).catch((e: Error) => toast(e.message, "err"));
  }, [a.proveedorId, toast]);

  const estado = ESTADOS_ALBARAN_COMPRA[a.estado];
  const nombre = a.proveedorTexto || "Proveedor";
  const centro = maestros.centros.find((c) => c.id === a.centroCosteId);
  const sinPrecio = edita ? form.lineas.filter((l) => l.precioUnitario.trim() === "").length : a.lineas.filter((l) => l.sinPrecio).length;
  const datos: [string, ReactNode][] = [
    ...(edita ? [] : [
      ["Proveedor", a.proveedorId ? <Enlace a={`/proveedores/${a.proveedorId}`}>{nombre}</Enlace> : nombre], ["Fecha de recepción", fecha(a.fecha)], ["Nº de albarán del proveedor", a.referencia],
      ["Almacén", a.almacenId && <Enlace a={`/almacenes/${a.almacenId}`}>{a.almacenNombre ?? "Almacén"}</Enlace>], ["Forma de pago", a.formaPagoNombre ?? a.formaPagoProveedor], ["Divisa", textoMoneda(a, "el proveedor")],
      ["Centro de coste", centro && textoCentro(centro)],
    ] as [string, ReactNode][]),
    [a.pedidos.length === 1 ? "Pedido" : "Pedidos", a.pedidos.length > 0 && <DocumentosEnlazados documentos={a.pedidos.map((p) => ({ id: p.id, numero: p.numeroCompleto }))} base="/pedidos-compra" />],
    [a.devoluciones?.length === 1 ? "Devolución al proveedor" : "Devoluciones al proveedor", !!a.devoluciones?.length && <DocumentosEnlazados documentos={a.devoluciones.map((d) => ({ id: d.id, numero: d.numeroCompleto, estado: d.estado ?? undefined }))} base="/devoluciones-compra" />],
    ["Repone la devolución", a.repone && <Enlace a={`/devoluciones-compra/${a.repone.id}`} className="mono">{a.repone.numeroCompleto}</Enlace>],
  ];
  const seDevuelve = a.estado !== "Anulado" && a.lineas.some((l) => l.productoId && l.cantidad > (l.cantidadDevuelta ?? 0));

  return (
    <ContextoMoneda.Provider value={edita ? moneda : monedaDe(a)}>
      <Ficha titulo={`Albarán de compra ${a.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => { if (edita) await guardar(); }}
        subtitulo={<><span>{nombre}</span><span>· {fecha(a.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {puede && a.puedeAnularse && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {edita && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar sin factura</button>}
            {puede && a.estado === "SinFactura" && <button type="button" className="btn small terciario" onClick={avisando(() => hacer("reabrir", "Pendiente de facturar de nuevo.")())}>Volver a abrir</button>}
            {a.estado !== "Anulado" && a.lineas.some((l) => l.productoId) && <button type="button" className="btn small terciario" onClick={() => setDialogo("etiquetas")}>Etiquetas</button>}
            <button type="button" className="btn small terciario" onClick={avisando(() => imprimir("?valorado=false"))}>Imprimir sin precios</button>
            <button type="button" className="btn small secondary" onClick={avisando(() => imprimir())}>Imprimir</button>
            <OtrosDisenos tipo="AlbaranCompra" onElegir={(diseno) => avisando(() => imprimir(`?diseno=${diseno}`))()} />
            {ir && puede && seDevuelve && <button type="button" className="btn small secondary" onClick={avisando(async () => { if (cambiado) await guardar(); ir(`/devoluciones-compra/nuevo?albaranes=${a.id}`); })}>Devolver</button>}
            {ir && sesion.tienePermiso("gasto.gestionar") && ["PendienteValorar", "PendienteFacturar", "FacturadoParcial"].includes(a.estado) && <button type="button" className="btn small secondary" onClick={avisando(facturar)}>Facturar</button>}
          </>
        }
        pestanas={[
          {
            id: "albaran", titulo: "Albarán",
            contenido: (
              <>
                {a.estado === "Anulado" && <p className="aviso error" role="note">Anulado el {fechaHora(a.cerradoEn)}: {a.motivoCierre}. La mercancía ha salido del almacén.</p>}
                {a.estado === "SinFactura" && <p className="aviso" role="note">Cerrado sin factura el {fechaHora(a.cerradoEn)}: {a.motivoCierre}.</p>}
                {sinPrecio > 0 && a.estado !== "Anulado" && <p className="aviso" role="note">{sinPrecio === 1 ? "1 línea pendiente de valorar" : `${sinPrecio} líneas pendientes de valorar`}. El precio se toma de la factura del proveedor.</p>}
                {edita && facturado && <p className="aviso" role="note">Facturado en parte: solo se modifican los precios de las líneas pendientes de facturar.</p>}
                {edita && <ProveedorDocumento proveedor={{ id: a.proveedorId, nombre, codigo: proveedor?.codigo }} />}
                <DatosDocumento datos={datos} />
                {edita && <CamposAlbaranCompra form={form} poner={poner} maestros={maestros} guardado={a} formaPagoProveedor={a.formaPagoProveedor} conPedidos={conPedidos} fechaFija={facturado} divisa={{ moneda, cambiar: cambiarDivisa, fija: facturado || conPedidos }} />}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita ? (
                  <>
                    <LineasAlbaranCompra lineas={form.lineas} onCambio={setLineas} articuloDe={articuloDe} proveedorId={a.proveedorId ?? ""} fecha={form.fecha} almacenes={maestros.almacenes} iva={{ proveedor, tipos, impuestos }} conRecargo={conRecargo}
                      conceptos={conceptos} facturado={facturado ? a : undefined} onRecuperar={a.proveedorId ? recuperar : undefined} />
                    {a.proveedorId && form.lineas.some((l) => l.productoId) && (
                      <label className="casilla"><input type="checkbox" checked={guardarPrecios ?? a.actualizarPrecios ?? true} onChange={(e) => setGuardarPrecios(e.target.checked)} /> Actualizar los precios del proveedor</label>
                    )}
                  </>
                ) : <AlbaranCompraLeido albaran={a} />}
              </>
            ),
          },
          {
            id: "transporte", titulo: "Transporte",
            contenido: edita ? <CamposTransporteCompra form={form} poner={poner} maestros={maestros} guardado={a} proveedor={proveedor} /> : <DatosDocumento datos={[
              ["Transportista", a.transportistaNombre && (a.transportistaId ? <Enlace a={`/transportistas/${a.transportistaId}`}>{a.transportistaNombre}</Enlace> : a.transportistaNombre)],
              ["Portes", a.portes !== "NoAplica" && PORTES_COMPRA.find((x) => x.valor === a.portes)?.nombre], ["Matrícula", a.matricula], ["Conductor", a.conductor], ["Salida", a.fechaSalida && fecha(a.fechaSalida)], ["Llegada", a.fechaLlegada && fecha(a.fechaLlegada)],
              ["Incoterm", nombreIncoterm(a.incoterm)], ["Bultos", a.bultos], ["Peso", a.pesoKg && `${cantidad(a.pesoKg)} kg`], ...datosInternacionales(a.internacional),
            ]} />,
          },
          ...(a.estado !== "Anulado" && a.lineas.some((l) => l.productoId) ? [{ id: "coste", titulo: "Coste de entrada", contenido: <CosteDeEntrada albaran={a} /> }] : []),
          { id: "facturas", titulo: "Facturas", contenido: a.gastoIds.length > 0 ? <GastosDeCompra ids={a.gastoIds} /> : <p className="vacio-ficha">Sin facturas.</p> },
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? <CamposNotas form={form} poner={poner} salen="en el albarán" /> : a.observaciones || a.notasInternas ? (
              <>
                {a.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{a.observaciones}</p></>}
                {a.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{a.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
          pestanaAdjuntos(`albaranes/${a.id}`, puede),
        ]} />
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${a.numeroCompleto}`} textoAceptar="Anular" onAceptar={hacer("anular", "Albarán anulado.")} onCancelar={() => setDialogo(null)}>
          La mercancía sale del almacén{a.pedidos.length > 0 && ` y vuelve a quedar pendiente en ${a.pedidos.length === 1 ? "su pedido" : "sus pedidos"}`}. El albarán conserva su número.
        </DialogoMotivo>
      )}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${a.numeroCompleto} sin factura`} textoAceptar="Cerrar sin factura" onAceptar={hacer("cerrar", "Albarán cerrado sin factura.")} onCancelar={() => setDialogo(null)}>
          La cantidad pendiente deja de esperar factura (muestras, reposiciones o regalos). El albarán se puede reabrir.
        </DialogoMotivo>
      )}
      {dialogo === "etiquetas" && <EtiquetasArticulos ids={[...new Set(a.lineas.flatMap((l) => (l.productoId ? [l.productoId] : [])))]} pedidas={etiquetasDeAlbaran(a.lineas)} onCerrar={() => setDialogo(null)} />}
      {para && (
        <RecuperarDePedidos pedidos={para.pedidos} puestas={form.lineas} guardadas={a.lineas} divisa={form.divisa} onCerrar={() => setPara(null)}
          onRecuperar={(nuevas) => { setLineas((antes) => conRecuperadas(antes, nuevas)); setPara(null); }} />
      )}
    </ContextoMoneda.Provider>
  );
}
