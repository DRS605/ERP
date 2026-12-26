import { Fragment, useCallback, useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { CamposNotas, nombreIncoterm, useMaestrosVenta } from "../components/CabeceraVenta";
import { EnEuros } from "../components/CampoDivisa";
import { ClienteDocumento } from "../components/ClienteDocumento";
import { CamposAlbaran, CamposEnvio } from "../components/DatosAlbaran";
import { EnLaFactura, FilasAparte, FilasConceptos, FilasSuplidos, puestosEnLinea, ResumenCargos } from "../components/CargosDocumento";
import { DescripcionLinea } from "../components/DescripcionLinea";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { TotalDocumento } from "../components/TotalDocumento";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { FacturarAlbaranes, facturasEmitidas } from "../components/FacturarAlbaranes";
import { ErrorFicha, Ficha } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { RecuperarLineas } from "../components/RecuperarLineas";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { abierto, conAlgoFacturado, cuerpoAlbaran, ESTADOS_ALBARAN, facturable, formularioDeAlbaran, type AlbaranVenta, type FormularioAlbaran, type LineaAlbaran } from "../lib/albaranesVenta";
import { cargosGuardados, useCargosDocumento } from "../lib/cargosVenta";
import { textoCentro } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { PORTES } from "../lib/comercioExterior";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { etiquetaCorta, nombreImpuesto, useImpuestos } from "../lib/impuestos";
import { conRecuperadas, faltaEnLineas, ivaDeLinea, lineasPorCalcular, type LineaEnAlbaran, type ParaAlbaran } from "../lib/lineasAlbaran";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, dineroEn, enLaDeSusDocumentos, monedaDe, textoMoneda, useCambioDeDivisa, useMonedaDeVenta } from "../lib/moneda";
import { aQuienSeFactura, useCambioDePagador, usePagador } from "../lib/pagadorVenta";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import { rutaCartaDeAlbaranes } from "../lib/cartasPorte";
import { rutaDevolver } from "../lib/devolucionesVenta";
import { rutaReclamar } from "../lib/reclamacionesVenta";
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

/** Un albarán de venta: lo que se entregó con sus lotes y sus precios, cómo se envió y qué facturas lo cobran. Mientras tenga algo por facturar se puede cambiar. */
export function FichaAlbaranVenta({ id, onCerrar, onCambio }: Props) {
  const [albaran, setAlbaran] = useState<AlbaranVenta | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<AlbaranVenta>(`/albaranes-venta/${id}`).then(setAlbaran), [id]);
  useEffect(() => {
    let vigente = true;
    api.get<AlbaranVenta>(`/albaranes-venta/${id}`).then((a) => vigente && setAlbaran(a)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  if (!albaran) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Albarán de venta" pestanas={[{ id: "albaran", titulo: "Albarán", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Albaran albaran={albaran} onCerrar={onCerrar} onCambio={(a) => { if (a) setAlbaran(a); else void leer(); onCambio(); }} />;
}

function Albaran({ albaran: a, onCerrar, onCambio }: { albaran: AlbaranVenta; onCerrar: () => void; onCambio: (cambiado?: AlbaranVenta) => void }) {
  const toast = useToast();
  const ir = useIr();
  const riesgo = useControlRiesgo();
  const puede = sesion.tienePermiso("factura.emitir");
  const edita = puede && abierto(a.estado);
  // Su carta de porte dice qué mercancía lleva: mientras valga, solo se cambian los precios y la cabecera.
  const conCarta = a.cartas.length > 0;
  const [form, setForm] = useState<FormularioAlbaran>(() => formularioDeAlbaran(a));
  const [dialogo, setDialogo] = useState<"anular" | "cerrar" | "enviar" | "facturar" | null>(null);
  const [recuperables, setRecuperables] = useState<ParaAlbaran | null>(null);
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const maestros = useMaestrosVenta(edita);
  const { impuestos } = useImpuestos(edita);
  const tiposIva = useTiposIvaEmpresa(edita);
  const pagador = usePagador(edita ? form.facturarAId : "", cliente, tiposIva, { otro: a.facturarAId ? { id: a.facturarAId, nombre: a.facturarANombre ?? "" } : null, formaPago: a.formaPagoCliente });
  const { ivaRegimen } = pagador;
  const direcciones = useDireccionesEnvio(edita ? cliente?.sujetoId : null);
  useEffect(() => {
    api.get<Cliente>(`/clientes/${a.clienteId}`).then((c) => setCliente(c ?? null)).catch(() => undefined);
  }, [a.clienteId]);
  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  const cerrados = conAlgoFacturado(a);
  const moneda = useMonedaDeVenta(form, form.fecha, a);
  const cargos = useCargosDocumento({ clienteId: abierto(a.estado) ? a.clienteId : "", facturarAId: aQuienSeFactura(form.facturarAId), lineas: edita ? lineasPorCalcular(form.lineas, suIva) : [], articulos: form.lineas.map((l) => l.productoId), fecha: form.fecha, repartidos: cerrados, moneda });
  const { empezar } = cargos;
  useEffect(() => {
    setForm(formularioDeAlbaran(a));
    empezar(a.clienteId, a.cargos);
  }, [a, empezar]);
  // Cómo quiere sus albaranes el cliente: es como se imprimen si no se dice otra cosa.
  const conPrecios = !!cliente?.albaranValorado;

  const poner = (cambio: Partial<FormularioAlbaran>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const cambiarPagador = useCambioDePagador({ form, poner, setLineas, cargos, cliente, actual: pagador, tiposIva, impuestos });
  const cambiarDivisa = useCambioDeDivisa({ form, poner, setLineas, cargos, moneda, fecha: form.fecha, guardada: a });
  const guardadas = useMemo(() => formularioDeAlbaran(a).lineas, [a]);
  // Con algo facturado, los cargos y abonos ya no se cambian: no se mandan.
  const cuerpo = () => ({ ...cuerpoAlbaran(form, suIva), cargos: cerrados ? null : cargos.cuerpo().cargos });
  const guardado = () => ({ ...cuerpoAlbaran(formularioDeAlbaran(a), suIva), cargos: cerrados ? null : cargosGuardados(a) });
  const cambiado = edita && JSON.stringify(cuerpo()) !== JSON.stringify(guardado());
  const sinPrecio = (edita ? form.lineas : a.lineas).filter((l) => l.precioUnitario === null).length;

  /** Null si el riesgo del cliente lo para: lo decide quien contesta al aviso. */
  async function guardar(): Promise<AlbaranVenta | null> {
    const falta = faltaEnLineas(form.lineas);
    if (falta) throw new ErrorFicha(falta, "albaran");
    let guardado: AlbaranVenta | null = null;
    await riesgo.ejecutar((cabeceras) => api.put<AlbaranVenta>(`/albaranes-venta/${a.id}`, cuerpo(), cabeceras), (g) => {
      guardado = g;
      onCambio(g);
      toast("Albarán guardado.", "ok");
    });
    return guardado;
  }
  async function facturar() {
    // Lo que se ha escrito se guarda antes: la factura lleva los precios del albarán.
    const listo = cambiado ? await guardar() : a;
    if (!listo) return;
    if (!facturable(listo.estado)) throw new Error("Indica el precio de todas las líneas antes de facturar.");
    setDialogo("facturar");
  }
  const recuperar = () => api.get<ParaAlbaran>(`/albaranes-venta/nuevo?clienteId=${a.clienteId}`).then(setRecuperables).catch((e: Error) => toast(e.message, "err"));
  const hacer = (que: "anular" | "cerrar" | "reabrir", mensaje: string) => async (motivo?: string) => {
    onCambio(await api.post<AlbaranVenta>(`/albaranes-venta/${a.id}/${que}`, motivo ? { motivo } : undefined));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const reabrir = () => hacer("reabrir", "Pendiente de facturar de nuevo.")().catch((e: Error) => toast(e.message, "err"));
  const imprimir = (valorado: boolean, mas = "") => descargarListado(`/albaranes-venta/${a.id}/pdf?valorado=${valorado}${mas}`, `Albaran-${a.numeroCompleto.replace(/\//g, "-")}.pdf`).catch((e: Error) => toast(e.message, "err"));

  const { dinero, unitario } = dineroEn(a.divisa);
  const estado = ESTADOS_ALBARAN[a.estado];
  const centro = maestros.centros.find((c) => c.id === a.centroCosteId);
  const lista = (datos: [string, ReactNode][]) => <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>;
  const suyos: [string, ReactNode][] = [
    ["Cliente", !edita && <Enlace a={`/clientes/${a.clienteId}`}>{a.clienteNombre}</Enlace>], ["Facturar a", !edita && a.facturarAId && <Enlace a={`/clientes/${a.facturarAId}`}>{a.facturarANombre}</Enlace>],
    ["Fecha", !edita && fecha(a.fecha)],
    ["Almacén", (!edita || maestros.almacenes.length < 2) && a.almacenId && <Enlace a={`/almacenes/${a.almacenId}`}>{a.almacenNombre ?? "Almacén"}</Enlace>],
    [a.pedidos.length === 1 ? "Pedido" : "Pedidos", a.pedidos.length > 0 && <DocumentosEnlazados documentos={a.pedidos} base="/pedidos-venta" />],
    [a.presupuestos?.length === 1 ? "Presupuesto" : "Presupuestos", !!a.presupuestos?.length && <DocumentosEnlazados documentos={a.presupuestos} base="/presupuestos" />],
    [a.facturas.length === 1 ? "Factura" : "Facturas", a.facturas.length > 0 && <DocumentosEnlazados documentos={a.facturas} base="/facturas" />],
    [a.devoluciones?.length === 1 ? "Devolución" : "Devoluciones", !!a.devoluciones?.length && <DocumentosEnlazados documentos={a.devoluciones} base="/devoluciones" />],
    ["Idioma", nombreDeIdioma(a.idioma).toLowerCase()],
    ["Sin facturar", a.basePendiente !== 0 && a.basePendiente !== a.base && dinero(a.basePendiente)],
  ];

  const tipoDe = (codigo: string) => {
    const d = a.totales?.desglose.find((x) => x.codigoIva === codigo);
    return d ? etiquetaCorta({ codigo, porcentaje: d.porcentaje }) : codigo;
  };
  const facturado = a.lineas.some((l) => l.cantidadFacturada > 0) && a.estado !== "Facturado";
  const devuelto = a.lineas.some((l) => l.cantidadDevuelta);
  const lotesDe = (l: LineaAlbaran) => l.lotes.map((x) => (l.kit || l.lotes.length > 1 ? `${x.lote} (${cantidad(x.cantidad)})` : x.lote)).join(", ");
  const leidas = (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas">
        <thead>
          <tr><th>Artículo</th><th className="num">Cantidad</th>{facturado && <th className="num">Facturado</th>}{devuelto && <th className="num">Devuelto</th>}<th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(a.lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th></tr>
        </thead>
        <tbody>
          {a.lineas.map((l) => (
            <Fragment key={l.id}>
              <tr>
                <td data-titulo="Artículo">
                  <div>
                    <DescripcionLinea linea={l} a={l.productoId && `/productos/${l.productoId}`} />
                    {l.lotes.length > 0 && <span className="dato-menor">Lote <span className="mono">{lotesDe(l)}</span></span>}
                  </div>
                </td>
                <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                {facturado && <td data-titulo="Facturado" className="num">{l.cantidadFacturada ? cantidad(l.cantidadFacturada) : ""}</td>}
                {devuelto && <td data-titulo="Devuelto" className="num">{l.cantidadDevuelta ? cantidad(l.cantidadDevuelta) : ""}</td>}
                <td data-titulo="Precio" className="num">{l.precioUnitario === null ? <span className="mal">Sin precio</span> : unitario(l.precioUnitario, 6)}</td>
                <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>
                <td data-titulo="Impuesto">{tipoDe(l.codigoIva)}</td>
                <td data-titulo="Base" className="num">{l.precioUnitario === null ? "" : dinero(l.base)}</td>
              </tr>
              <FilasConceptos conceptos={puestosEnLinea(a.cargos, l.id)} columnas={6 + Number(facturado) + Number(devuelto)} />
            </Fragment>
          ))}
        </tbody>
      </table>
    </div>
  );
  const t = a.totales;
  const totales = t && (
    <>
      <div className="totales-documento">
        <FilasAparte cargos={a.cargos} neto={a.lineas.reduce((suma, l) => suma + l.base, 0)} />
        <TotalDocumento etiqueta="Base imponible" valor={dinero(t.base)} />
        {t.desglose.filter((d) => d.base !== 0 || t.desglose.length === 1).map((d) => <TotalDocumento key={`${d.codigoIva}`} etiqueta={`${nombreImpuesto([d.codigoIva])} ${cantidad(d.porcentaje)} %${t.desglose.length > 1 ? ` de ${dinero(d.base)}` : ""}`} valor={dinero(d.cuota)} />)}
        {t.recargo !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={dinero(t.recargo)} />}
        <FilasSuplidos cargos={a.cargos} />
        <TotalDocumento etiqueta="Total" valor={dinero(t.total)} fuerte />
      </div>
      <EnEuros total={t.total} />
      <ResumenCargos cargos={a.cargos} />
      <EnLaFactura cargos={cargos.enLaFactura} />
    </>
  );

  const envio = edita ? (
    <CamposEnvio form={form} poner={poner} maestros={maestros} direcciones={direcciones ?? []} />
  ) : lista([
    ["Dirección de envío", a.direccionEnvio], ["Transportista", a.transportistaId && <Enlace a={`/transportistas/${a.transportistaId}`}>{a.transportistaNombre ?? "Transportista"}</Enlace>],
    ["Portes", a.portes !== "NoAplica" && PORTES.find((p) => p.valor === a.portes)?.nombre], ["Matrícula", a.matricula], ["Conductor", a.conductor], ["Salida", a.fechaSalida && fecha(a.fechaSalida)],
    ["Recibido el", a.fechaLlegada && fecha(a.fechaLlegada)], ["Incoterm", nombreIncoterm(a.incoterm)], ["Bultos", a.bultos], ["Peso", a.pesoKg && `${cantidad(a.pesoKg)} kg`],
  ]);

  return (
    <ContextoMoneda.Provider value={edita ? moneda : monedaDe(a)}>
      <Ficha titulo={`Albarán ${a.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar}
        onGuardar={async () => { if (edita) await guardar(); }}
        principal={edita ? { texto: "Facturar", onHacer: facturar } : undefined}
        subtitulo={<><span>{a.clienteNombre}</span><span>· {fecha(a.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {puede && a.estado !== "Anulado" && a.lineas.every((l) => l.cantidadFacturada === 0 && !l.cantidadDevuelta) && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {edita && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar sin factura</button>}
            {puede && a.estado === "SinFactura" && <button type="button" className="btn small terciario" onClick={() => void reabrir()}>Volver a abrir</button>}
            {puede && ir && a.estado !== "Anulado" && a.lineas.some((l) => l.productoId && l.cantidad > (l.cantidadDevuelta ?? 0)) && <button type="button" className="btn small terciario" onClick={() => ir(rutaDevolver("albaran", a.id))}>Devolver</button>}
            {puede && ir && a.estado !== "Anulado" && <button type="button" className="btn small terciario" onClick={() => ir(rutaReclamar("albaran", a.id))}>Reclamación</button>}
            {a.estado !== "Anulado" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>Enviar</button>}
            <button type="button" className="btn small terciario" onClick={() => void imprimir(!conPrecios)}>{conPrecios ? "Imprimir sin precios" : "Imprimir con precios"}</button>
            {nombreDeIdioma(a.idioma) && <button type="button" className="btn small terciario" onClick={() => void imprimir(conPrecios, EN_ESPANOL.replace("?", "&"))}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={() => void imprimir(conPrecios)}>Imprimir</button>
            <OtrosDisenos tipo="AlbaranVenta" onElegir={(diseno) => void imprimir(conPrecios, `&diseno=${diseno}`)} />
          </>
        }
        pestanas={[
          {
            id: "albaran", titulo: "Albarán",
            contenido: (
              <>
                {a.estado === "Anulado" && <p className="aviso error" role="note">Anulado el {fechaHora(a.cerradoEn)}: {a.motivoCierre}. La mercancía volvió al almacén.</p>}
                {a.estado === "SinFactura" && <p className="aviso" role="note">Cerrado sin factura el {fechaHora(a.cerradoEn)}: {a.motivoCierre}.</p>}
                {a.estado === "Devuelto" && <p className="aviso" role="note">Devuelto por completo: sin cantidades pendientes de facturar.</p>}
                {edita && devuelto && <p className="aviso" role="note">Devuelto {a.lineas.filter((l) => l.cantidadDevuelta).map((l) => `${cantidad(l.cantidadDevuelta!)} de «${l.descripcion}»`).join(", ")}. La cantidad sin facturar se ha descontado.</p>}
                {sinPrecio > 0 && abierto(a.estado) && <p className="aviso" role="note">{sinPrecio === 1 ? "1 línea sin precio" : `${sinPrecio} líneas sin precio`}: el albarán no se puede facturar.</p>}
                {/* Con algo ya facturado, no cambia a quién se factura. */}
                {edita && <ClienteDocumento cliente={{ id: a.clienteId, nombre: a.clienteNombre, codigo: cliente?.codigo }} pagador={pagador} onPagador={cerrados ? undefined : cambiarPagador} />}
                {lista([...suyos, ...(edita ? [] : [["Referencia", a.referencia], ["Comercial", a.comercialNombre], ["Forma de pago", a.formaPagoNombre ?? a.formaPagoCliente], ["Divisa", textoMoneda(a)], ["Centro de coste", centro && textoCentro(centro)]] as [string, ReactNode][])])}
                {edita && <CamposAlbaran form={form} poner={poner} maestros={maestros} formaPagoCliente={pagador.formaPago} suAlmacen={a.almacenId ?? ""} almacenFijo={conCarta}
                  divisa={{ moneda, cambiar: cambiarDivisa, fija: cerrados || form.lineas.some((l) => l.origen) }} />}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita && conCarta && <p className="aviso" role="note">En la carta de porte {a.cartas[0].numeroCompleto}: para modificar las cantidades, {a.cartas[0].envios > 1 ? "retira antes el albarán de la carta o anúlala" : "anúlala antes"}.</p>}
                {edita ? (
                  <LineasVenta lineas={form.lineas} onCambio={setLineas} clienteId={a.clienteId} facturarAId={aQuienSeFactura(form.facturarAId)} fecha={form.fecha} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen}
                    conRecargo={pagador.conRecargo} guardadas={a.lineas} mismoAlmacen={form.almacenId === (a.almacenId ?? "")} soloPrecios={conCarta} cargos={cargos} cargosCerrados={cerrados ? a.cargos ?? [] : undefined} onRecuperar={() => void recuperar()} />
                ) : <>{leidas}{totales}</>}
                {a.mencionPlastico && <p className="mencion-documento">{a.mencionPlastico}</p>}
              </>
            ),
          },
          {
            id: "envio", titulo: "Envío",
            contenido: (
              <>
                {envio}
                {a.cartas.length > 0 ? lista([[a.cartas.length === 1 ? "Carta de porte" : "Cartas de porte", <DocumentosEnlazados documentos={a.cartas.map((c) => ({ id: c.id, numero: c.numeroCompleto }))} base="/cartas-porte" />]])
                  : a.estado !== "Anulado" && puede && ir && <p><button type="button" className="btn small secondary" onClick={() => ir(rutaCartaDeAlbaranes([a.id]))}>Crear carta de porte</button></p>}
              </>
            ),
          },
          { id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo="Albaran" id={a.id} version={a.estado} /> },
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? (
              <CamposNotas form={form} poner={poner} salen="en el albarán y en su factura" />
            ) : a.observaciones || a.notasInternas ? (
              <>
                {a.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{a.observaciones}</p></>}
                {a.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{a.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
        ]} />
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${a.numeroCompleto}`} textoAceptar="Anular" onAceptar={hacer("anular", "Albarán anulado.")} onCancelar={() => setDialogo(null)}>
          La mercancía vuelve a su almacén y a su lote{(a.pedidos.length > 0 || !!a.presupuestos?.length) && `, y ${a.pedidos.length > 0 ? "el pedido" : "el presupuesto"} vuelve a tenerla por servir`}. El albarán conserva su número.
        </DialogoMotivo>
      )}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${a.numeroCompleto} sin factura`} textoAceptar="Cerrar sin factura" onAceptar={hacer("cerrar", "Albarán cerrado sin factura.")} onCancelar={() => setDialogo(null)}>
          La cantidad pendiente no se facturará (muestras, reposiciones o regalos). El albarán se puede reabrir.
        </DialogoMotivo>
      )}
      {recuperables && (
        <RecuperarLineas documentos={recuperables.documentos ?? []} albaranes={recuperables.albaranes} puestas={form.lineas} guardadas={guardadas} divisa={form.divisa} onCerrar={() => setRecuperables(null)}
          onRecuperar={(nuevas) => { enLaDeSusDocumentos(recuperables.documentos ?? [], nuevas, { form, poner, cambiarDivisa }); setLineas((antes) => conRecuperadas(antes, nuevas)); setRecuperables(null); }} />
      )}
      {dialogo === "enviar" && <EnviarDocumento que={`el albarán ${a.numeroCompleto}`} ruta={`/albaranes-venta/${a.id}`} idioma={a.idioma} onCerrar={() => setDialogo(null)} />}
      {dialogo === "facturar" && (
        <FacturarAlbaranes albaranes={[a]} riesgo={riesgo} onCerrar={() => setDialogo(null)}
          onHechas={(f) => { setDialogo(null); toast(facturasEmitidas(f), "ok"); onCambio(); }} />
      )}
      {riesgo.dialogo}
    </ContextoMoneda.Provider>
  );
}
