import { useCallback, useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { Adjuntos } from "../components/Adjuntos";
import { AvisoAprobacion, pestanaAprobacion } from "../components/Aprobacion";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposFacturaCompra } from "../components/DatosFacturaCompra";
import { CamposRectificacion } from "../components/DatosRectificacion";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { ImpuestosFacturaCompra, ImpuestosLeidos, TotalesFacturaCompra } from "../components/ImpuestosFacturaCompra";
import { LineasFacturaCompra, LineasFacturaLeidas, useCuentasDeCompra } from "../components/LineasFacturaCompra";
import { LineasPorAbonar } from "../components/LineasPorAbonar";
import { AsientoDocumento } from "../components/AsientoDocumento";
import { PagoFacturaCompra, usePagosDeFactura, VencimientosEscritos } from "../components/PagoFacturaCompra";
import { RecuperarParaFactura } from "../components/RecuperarParaFactura";
import { textoCentro } from "../lib/centrosCoste";
import { useAprobaciones } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { descargarDocumentoCompra, nombreDocumento, textoFirma, type DocumentoExpedido } from "../lib/documentosCompra";
import {
  conLasDeDocumentos, cuerpoAdjuntoFactura, cuerpoFacturaCompra, facturaPorCalcular, faltaEnFactura, formularioDeFacturaCompra, plazosDeFactura, sinUsar, situacionDeFacturaCompra, TIPOS_ADJUNTO_FACTURA, type AdjuntoFactura, type FacturaCompra,
  type FacturaCompraAbierta, type FacturaCompraPrevista, type FormularioFacturaCompra, type LineaFacturaForm, type ParaFacturaCompra,
} from "../lib/facturasCompra";
import { fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { useImpuestos } from "../lib/impuestos";
import { ContextoMoneda, monedaDe, textoMoneda, useMonedaDeVenta } from "../lib/moneda";
import { useArticulosDeLineas } from "../lib/pedidosCompra";
import { usePrevisto } from "../lib/previsto";
import { causaDeCompra, CLAVES_RECTIFICACION_COMPRA, enNegativo, METODOS_RECTIFICACION_COMPRA, rectificadaDe } from "../lib/rectificativasCompra";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { FichaDua } from "./FichaDua";
import { SIN_CONCEPTOS, useCuotasDeLineas } from "./NuevaFacturaCompra";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Una factura de compra: sus líneas e impuestos, cuándo vence y qué se ha pagado, su asiento y los documentos de los que sale. */
export function FichaFacturaCompra({ id, onCerrar, onCambio }: Props) {
  const [abierta, setAbierta] = useState<FacturaCompraAbierta | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<FacturaCompraAbierta>(`/compras/facturas/${id}`), [id]);
  useEffect(() => {
    let vigente = true;
    leer().then((a) => vigente && setAbierta(a)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [leer]);
  if (!abierta) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Factura de compra" pestanas={[{ id: "factura", titulo: "Factura", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  // Una declaración aduanera tiene su propia ficha.
  if (abierta.factura.dua) return <FichaDua id={id} onCerrar={onCerrar} onCambio={onCambio} />;
  return (
    <Abierta abierta={abierta} onCerrar={onCerrar} onAdjuntos={(adjuntos) => { setAbierta((x) => x && { ...x, adjuntos }); onCambio(); }}
      onCambio={async () => { setAbierta(await leer()); onCambio(); }} />
  );
}

/** Lo escrito, para saber si ha cambiado algo. */
const escrito = (form: FormularioFacturaCompra) => JSON.stringify(cuerpoFacturaCompra(form));

function Abierta({ abierta: a, onCerrar, onCambio, onAdjuntos }: { abierta: FacturaCompraAbierta; onCerrar: () => void; onCambio: () => Promise<void>; onAdjuntos: (adjuntos: AdjuntoFactura[]) => void }) {
  const f = a.factura;
  const toast = useToast();
  const puede = sesion.tienePermiso("gasto.gestionar");
  const edita = puede && f.estado !== "Anulado";
  /** Las que la corrigen, sin las anuladas. */
  const rectificativas = (a.rectificativas ?? []).filter((r) => r.estado !== "Anulado");
  /** El recibo o la autofactura ya se ha expedido, o la factura está rectificada: sus líneas y sus importes no cambian. */
  const fijo = !!f.documentoExpedido || rectificativas.length > 0;
  const rectifica = f.rectificacion;
  const ir = useIr();
  const [form, setForm] = useState<FormularioFacturaCompra>(() => formularioDeFacturaCompra(f));
  const [dialogo, setDialogo] = useState<"anular" | null>(null);
  const aprobaciones = useAprobaciones("Gasto", f.id, a);
  const [para, setPara] = useState<ParaFacturaCompra | null>(null);
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  const [buscando, setBuscando] = useState(false);
  const [rectificando, setRectificando] = useState(false);
  const maestros = useMaestrosCompra(true);
  const { impuestos } = useImpuestos(true);
  const tipos = useTiposIvaEmpresa(edita);
  const plan = useCuentasDeCompra(true);
  const { pagos, leer: leerPagos } = usePagosDeFactura(f.id, a);
  useEffect(() => {
    setForm(formularioDeFacturaCompra(f));
    setBuscando(false);
    if (!f.proveedorId) { setProveedor(null); return; }
    let vigente = true;
    api.get<Proveedor>(`/proveedores/${f.proveedorId}`).then((x) => vigente && setProveedor(x ?? null)).catch(() => undefined);
    return () => { vigente = false; };
  }, [f]);

  const deCambio = form.fechaOperacion || form.fechaFactura;
  const guardada = useMemo(() => ({ ...f, fecha: f.fechaOperacion ?? f.fechaFactura ?? f.fecha }), [f]);
  const moneda = useMonedaDeVenta(form, deCambio, guardada);
  const poner = (cambio: Partial<FormularioFacturaCompra>) => setForm((x) => ({ ...x, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaFacturaForm[]>) => setForm((x) => ({ ...x, lineas: typeof cambio === "function" ? cambio(x.lineas) : cambio })));
  const articuloDe = useArticulosDeLineas(edita && !fijo ? form.lineas : []);
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos: SIN_CONCEPTOS, poner, moneda, fecha: deCambio, guardada });
  useCuotasDeLineas(form, poner);
  const conDocumentos = form.lineas.some((l) => l.origen || l.guardada?.origen) || !!form.rectifica?.facturas.some((x) => x.facturaId);
  const pagada = (pagos?.pagado ?? 0) !== 0;

  // Mientras no llega su ficha, sigue siendo el que tenía.
  const otro = proveedor && proveedor.id !== f.proveedorId;
  const nombre = otro ? proveedor.nombre : f.proveedorTexto || "Proveedor";
  const deQuien = { proveedorId: otro ? proveedor.id : f.proveedorId, proveedorTexto: nombre };
  const igual = useMemo(() => escrito(formularioDeFacturaCompra(f)), [f]);
  const cambiada = edita && (escrito(form) !== igual || !!otro);
  const previsto = usePrevisto<FacturaCompraPrevista>("/compras/facturas/calcular", cambiada && !fijo ? facturaPorCalcular(form, deQuien, f.id) : null, (p) => Array.isArray(p?.factura?.lineas));
  const prevista = cambiada && !fijo ? previsto.prevista?.factura ?? f : f;
  const alDia = !cambiada || fijo || previsto.alDia;

  async function guardar() {
    const falta = faltaEnFactura(form.lineas, form.rectifica);
    if (falta) throw new ErrorFicha(falta, "factura");
    await api.put(`/compras/facturas/${f.id}`, { ...cuerpoFacturaCompra(form), ...deQuien });
    toast("Factura guardada.", "ok");
    await onCambio();
  }
  const avisando = (hacer: () => Promise<unknown>) => () => void hacer().catch((e: Error) => toast(e.message, "err"));
  const recuperar = avisando(async () => setPara(await api.get<ParaFacturaCompra>(`/compras/facturas/nueva?proveedorId=${deQuien.proveedorId}`)));

  /** Una de importación sin la declaración con la que se deduce su IVA. */
  const sinDua = !!f.importacion && !rectifica && f.estado !== "Anulado" && !(a.declaraciones ?? []).some((x) => x.estado !== "Anulado");
  const situacion = f.estado === "Anulado" ? { nombre: "Anulada", clase: "err" } : f.estado === "PendienteAprobacion" ? { nombre: "Pendiente de aprobación", clase: "warn" } : pagos && situacionDeFacturaCompra(pagos);
  const centro = maestros.centros.find((c) => c.id === f.centroCosteId);
  const titulo = f.numeroCompleto ?? "";
  const datos: [string, ReactNode][] = edita ? [] : [
    ["Proveedor", f.proveedorId ? <Enlace a={`/proveedores/${f.proveedorId}`}>{nombre}</Enlace> : nombre], ["NIF", f.proveedorNif],
    [f.documentoExpedido ? nombreDocumento(f.documentoExpedido, !!rectifica) : "Nº de factura del proveedor", f.numeroFacturaProveedor && <span className="mono">{f.numeroFacturaProveedor}</span>], ["Fecha de la factura", !fijo && f.fechaFactura && fecha(f.fechaFactura)],
    ["Fecha de registro", fecha(f.fecha)], ["Fecha de operación", f.fechaOperacion && fecha(f.fechaOperacion)], ["Forma de pago", a.formaPago.nombre], ["Divisa", textoMoneda(f, "el proveedor")], ["Centro de coste", centro && textoCentro(centro)],
    ["Lugar de la operación", f.lugarOperacion], ["Concepto", f.concepto],
  ];
  const rectificadas = rectifica?.facturas ?? [];
  const rectificacion: [string, ReactNode][] = !rectifica ? [] : [
    ["Causa", causaDeCompra(rectifica.causa)?.nombre ?? rectifica.causa], ["Método", METODOS_RECTIFICACION_COMPRA.find((m) => m.valor === rectifica.metodo)?.nombre],
    ["Clave de declaración", CLAVES_RECTIFICACION_COMPRA.find((c) => c.valor === rectifica.clave)?.nombre], ["Motivo", rectifica.explicacion],
    ["Periodo del descuento", rectifica.desde && rectifica.hasta && `${fecha(rectifica.desde)} – ${fecha(rectifica.hasta)}`],
    [rectificadas.length === 1 ? "Factura rectificada" : "Facturas rectificadas", rectificadas.length > 0 && rectificadas.map((x, i) => (
      <span key={x.facturaId ?? i}>{i > 0 && ", "}{x.facturaId ? <Enlace a={`/facturas-compra/${x.facturaId}`} className="mono entero">{x.numero}</Enlace> : <span className="mono entero">{x.numero}</span>} del {fecha(x.fecha)}</span>
    ))],
  ];
  /** Una que abona no tiene vencimientos: se descuenta o se reembolsa. */
  const aPagar = !rectifica || (prevista.totalDivisa ?? prevista.total) > 0;

  return (
    <ContextoMoneda.Provider value={edita ? moneda : monedaDe(f)}>
      <Ficha titulo={`${rectifica ? "Factura rectificativa de compra" : "Factura de compra"} ${titulo}`.trim()} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => { if (edita) await guardar(); }}
        subtitulo={<><span>{nombre}</span><span>· {fecha(f.fechaFactura ?? f.fecha)}</span>{situacion && <span className={`pill ${situacion.clase}`}>{situacion.nombre}</span>}</>}
        acciones={
          <>
            {edita && rectificativas.length === 0 && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {ir && !rectifica && f.estado === "Registrado" && a.albaranes.length > 0 && sesion.tienePermiso("compra.gestionar") && <button type="button" className="btn small secondary" onClick={() => ir(`/devoluciones-compra/nuevo?factura=${f.id}`)}>Devolver mercancía</button>}
            {ir && puede && f.estado === "Registrado" && !rectificativas.some((r) => r.metodo === "Sustitucion") && <button type="button" className="btn small secondary" onClick={() => ir(`/facturas-compra/nuevo?rectifica=${f.id}`)}>Registrar rectificativa</button>}
            {ir && puede && sinDua && <button type="button" className="btn small secondary" onClick={() => ir(`/importaciones/nuevo?facturas=${f.id}`)}>Registrar DUA</button>}
            {f.documentoExpedido && <button type="button" className="btn small secondary" onClick={avisando(() => descargarDocumentoCompra(f))}>Imprimir</button>}
          </>
        }
        pestanas={[
          {
            id: "factura", titulo: "Factura",
            contenido: (
              <>
                {f.estado === "Anulado" && <p className="aviso error" role="note"><span>Anulada{f.anuladoEn && ` el ${fechaHora(f.anuladoEn)}`}{f.anuladoPor && ` por ${f.anuladoPor}`}{f.motivoAnulacion && `: ${f.motivoAnulacion}`}.</span></p>}
                {f.estado === "PendienteAprobacion" && <AvisoAprobacion solicitudes={aprobaciones} onResuelta={() => void onCambio()}>Pendiente de aprobación: no se paga ni se contabiliza hasta que se aprueba.</AvisoAprobacion>}
                {f.documentoExpedido && <Firma factura={f} documento={f.documentoExpedido} puede={edita} onCambio={onCambio} />}
                {edita && (buscando ? (
                  <div className="rejilla">
                    <Campo etiqueta="Proveedor o acreedor" id="fcp_prov" ancho={4}><BuscadorProveedor id="fcp_prov" autoFocus onElegir={(p) => { setProveedor(p); setBuscando(false); }} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => setBuscando(false)}>Cancelar</button></div>
                  </div>
                ) : <ProveedorDocumento proveedor={{ id: deQuien.proveedorId, nombre, codigo: proveedor?.codigo }} onOtro={fijo || pagada || conDocumentos ? undefined : () => setBuscando(true)} />)}
                <DatosDocumento datos={[...datos, ["Rectificada por", !!a.rectificativas?.length && <DocumentosEnlazados documentos={a.rectificativas.map((r) => ({ id: r.id, numero: r.numeroProveedor ?? r.numero, estado: r.estado }))} base="/facturas-compra" />],
                  [a.declaraciones?.length === 1 ? "Declaración de importación" : "Declaraciones de importación", !!a.declaraciones?.length && <DocumentosEnlazados documentos={a.declaraciones.map((x) => ({ id: x.id, numero: x.mrn, estado: x.estado }))} base="/importaciones" />]]} />
                {edita && (
                  <CamposFacturaCompra form={form} poner={poner} maestros={maestros} formaPago={a.formaPago} documento={f.documentoExpedido ?? null} numeroDocumento={f.numeroFacturaProveedor} sinFicha={!deQuien.proveedorId} fijo={fijo}
                    divisa={{ moneda, cambiar: cambiarDivisa, fija: conDocumentos || pagada }} />
                )}
                {edita && form.rectifica ? (
                  <CamposRectificacion rectifica={form.rectifica} onCambio={(r) => poner({ rectifica: r })} proveedor={{ id: deQuien.proveedorId, nombre }} conLineas fijo={fijo}
                    onElegidas={(facturas) => poner({ rectifica: { ...form.rectifica!, facturas: [...form.rectifica!.facturas, ...facturas.map(rectificadaDe)] } })} />
                ) : rectifica && <><h3 className="seccion-ficha">Rectificación</h3><DatosDocumento datos={rectificacion} /></>}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita && !fijo ? (
                  <>
                    <LineasFacturaCompra lineas={form.lineas} onCambio={setLineas} articuloDe={articuloDe} proveedorId={deQuien.proveedorId ?? ""} fecha={form.fechaFactura} iva={{ proveedor, tipos, impuestos }} centros={maestros.centros} plan={plan}
                      prevista={alDia ? prevista : null} resta={enNegativo(form.rectifica)} textoRecuperar={form.rectifica ? "Líneas de la factura rectificada" : undefined}
                      onRecuperar={form.rectifica ? (form.rectifica.facturas.some((x) => x.facturaId) ? () => setRectificando(true) : undefined) : deQuien.proveedorId ? recuperar : undefined} />
                    <h3 className="seccion-ficha">Impuestos y retención</h3>
                    <ImpuestosFacturaCompra form={form} poner={poner} prevista={prevista} alDia={alDia} impuestos={impuestos} />
                    {previsto.error && <p className="aviso error" role="alert">{previsto.error}</p>}
                    {cambiada && previsto.alDia && previsto.prevista?.avisos.map((x) => <p key={x} className="aviso" role="note">{x}</p>)}
                  </>
                ) : (
                  <>
                    <LineasFacturaLeidas factura={f} centros={maestros.centros} plan={plan} />
                    <ImpuestosLeidos factura={f} impuestos={impuestos} />
                    <TotalesFacturaCompra factura={f} impuestos={impuestos} />
                  </>
                )}
              </>
            ),
          },
          {
            id: "pagos", titulo: "Vencimientos y pagos",
            contenido: form.plazos
              ? <VencimientosEscritos plazos={form.plazos} onCambio={(plazos) => poner({ plazos })} factura={prevista} textoDescartar="Descartar los cambios" />
              : <PagoFacturaCompra factura={f} pagos={pagos} medio={maestros.formasPago.find((x) => x.id === f.formaPagoId)?.medio} onEditar={edita && !pagada && aPagar ? () => poner({ plazos: plazosDeFactura(prevista) }) : undefined} onCambio={() => { leerPagos(); void onCambio(); }} />,
          },
          { id: "contabilidad", titulo: "Contabilidad", contenido: <AsientoDocumento ruta={`/compras/facturas/${f.id}/asiento`} version={a} etiqueta="Asiento de la factura" /> },
          {
            id: "documentos", titulo: "Documentos", contenido: (
              <>
                <DatosDocumento datos={[
                  [a.albaranes.length === 1 ? "Albarán" : "Albaranes", a.albaranes.length > 0 && <DocumentosEnlazados documentos={a.albaranes.map((x) => ({ id: x.id, numero: x.numeroCompleto }))} base="/albaranes-compra" />],
                  [a.pedidos.length === 1 ? "Pedido" : "Pedidos", a.pedidos.length > 0 && <DocumentosEnlazados documentos={a.pedidos.map((x) => ({ id: x.id, numero: x.numeroCompleto }))} base="/pedidos-compra" />],
                  [a.devoluciones?.length === 1 ? "Devolución al proveedor" : "Devoluciones al proveedor", !!a.devoluciones?.length && <DocumentosEnlazados documentos={a.devoluciones.map((x) => ({ id: x.id, numero: x.numeroCompleto, estado: x.estado ?? undefined }))} base="/devoluciones-compra" />],
                ]} />
                <h3 className="seccion-ficha">Documentos adjuntos</h3>
                <Adjuntos adjuntos={a.adjuntos} puede={puede} tipos={TIPOS_ADJUNTO_FACTURA} nombre="Documentos adjuntos" textoAnadir="Adjuntar documento" vacio="Sin documentos." ruta={(id) => `/compras/facturas/${f.id}/adjuntos/${id}`}
                  subir={async (x) => onAdjuntos(await api.post<AdjuntoFactura[]>(`/compras/facturas/${f.id}/adjuntos`, await cuerpoAdjuntoFactura(x)))} quitar={async (id) => onAdjuntos(await api.del<AdjuntoFactura[]>(`/compras/facturas/${f.id}/adjuntos/${id}`))} />
              </>
            ),
          },
          ...pestanaAprobacion(aprobaciones),
          {
            id: "notas", titulo: "Notas",
            contenido: (
              <>
                {edita ? <div className="rejilla"><Campo etiqueta="Notas internas" id="fcp_notas" ancho={6}><textarea id="fcp_notas" rows={5} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo></div>
                  : f.notasInternas ? <p className="observaciones-documento">{f.notasInternas}</p> : <p className="vacio-ficha">Sin notas.</p>}
                {f.registradoPor && <DatosDocumento datos={[["Registrada por", `${f.registradoPor}${f.creadoEn ? `, ${fechaHora(f.creadoEn)}` : ""}`]]} />}
              </>
            ),
          },
        ]} />
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${titulo}`} textoAceptar="Anular" onCancelar={() => setDialogo(null)}
          onAceptar={async (motivo) => { await api.post(`/compras/facturas/${f.id}/anular`, { motivo }); setDialogo(null); toast("Factura anulada.", "ok"); await onCambio(); }}>
          Se revierte su asiento{rectifica && ", y lo descontado de otras facturas vuelve a quedar pendiente de pago"}{a.albaranes.length + a.pedidos.length > 0 && " y sus albaranes y pedidos vuelven a quedar pendientes de facturar"}. La factura conserva su número de registro.
        </DialogoMotivo>
      )}
      {rectificando && form.rectifica && (
        <LineasPorAbonar rectifica={form.rectifica} puestas={form.lineas} rectificativaId={f.id} onCerrar={() => setRectificando(false)} onAnadir={(nuevas) => { setLineas((antes) => [...antes.filter((l) => !sinUsar(l)), ...nuevas]); setRectificando(false); }} />
      )}
      {para && (
        <RecuperarParaFactura para={para} puestas={form.lineas} divisa={form.divisa} moneda={form} onCerrar={() => setPara(null)} onRecuperar={(r) => { setLineas((antes) => conLasDeDocumentos(antes, r.lineas, para)); setPara(null); }} />
      )}
    </ContextoMoneda.Provider>
  );
}

/** Si consta la firma del titular en el recibo, o la conformidad del proveedor en la autofactura. */
function Firma({ factura: f, documento, puede, onCambio }: { factura: FacturaCompra; documento: DocumentoExpedido; puede: boolean; onCambio: () => Promise<void> }) {
  const toast = useToast();
  const [dia, setDia] = useState(hoyIso());
  const anotar = (quitar: boolean) => void (async () => {
    try {
      if (quitar) await api.del(`/gastos/${f.id}/firma`);
      else await api.post(`/gastos/${f.id}/firma`, { fecha: dia });
      await onCambio();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido registrar la firma.", "err");
    }
  })();
  return (
    <div className="firma-documento">
      <span className={`pill ${f.firmadoEn ? "ok" : "warn"}`}>{textoFirma(documento, f.firmadoEn)}</span>
      {f.firmadoEn && <span>{fecha(f.firmadoEn)}</span>}
      {puede && (f.firmadoEn ? <button type="button" className="btn small ghost" onClick={() => anotar(true)}>Quitar firma</button> : (
        <>
          <input type="date" aria-label="Fecha de la firma" min={f.fecha} value={dia} onChange={(e) => setDia(e.target.value)} />
          <button type="button" className="btn small secondary" onClick={() => anotar(false)}>{documento === "Autofactura" ? "Registrar conformidad" : "Registrar firma"}</button>
        </>
      ))}
    </div>
  );
}
