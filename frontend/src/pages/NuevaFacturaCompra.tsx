import { useEffect, useRef, useState, type ReactNode, type SetStateAction } from "react";
import { AdjuntosPorSubir } from "../components/Adjuntos";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposFacturaCompra } from "../components/DatosFacturaCompra";
import { CamposRectificacion } from "../components/DatosRectificacion";
import { DiferenciasRecibida, ProveedorSinFicha } from "../components/DatosRecibida";
import { DocumentoRecibido } from "../components/DocumentoRecibido";
import { EnCurso } from "../components/DocumentoLeido";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { ImpuestosFacturaCompra } from "../components/ImpuestosFacturaCompra";
import { LineasFacturaCompra, useCuentasDeCompra } from "../components/LineasFacturaCompra";
import { LineasPorAbonar } from "../components/LineasPorAbonar";
import { VencimientosEscritos } from "../components/PagoFacturaCompra";
import { RecuperarParaFactura } from "../components/RecuperarParaFactura";
import { useCampoSerie } from "../components/SelectorSerie";
import { api } from "../lib/cliente";
import { conceptosApartados, cuantosConceptos } from "../lib/conceptosAcreedor";
import { facturasPorAbonar, rectificativaDeDevoluciones, type AbonoDeDevolucion } from "../lib/devolucionesCompra";
import { documentoPara } from "../lib/documentosCompra";
import {
  conLasDeDocumentos, cuantoPendiente, cuerpoAdjuntoFactura, cuerpoFacturaCompra, facturaCompraVacia, facturaPorCalcular, faltaEnFactura, lineaDeFactura, queSuma, sinUsar, TIPOS_ADJUNTO_FACTURA, type FacturaCompra, type FacturaCompraAbierta,
  type FacturaCompraPrevista, type FormularioFacturaCompra, type LineaFacturaForm, type LineasParaFactura, type ParaFacturaCompra,
} from "../lib/facturasCompra";
import { facturaPropuesta, type PropuestaRecibida, type Recibida } from "../lib/facturasRecibidas";
import { eur } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { ContextoMoneda, useDinero, useMonedaDeVenta, useMonedaPropuesta } from "../lib/moneda";
import { useArticulosDeLineas } from "../lib/pedidosCompra";
import { usePrevisto } from "../lib/previsto";
import { enNegativo, monedaDeRectificada, rectificacionVacia, rectificadaDe } from "../lib/rectificativasCompra";
import { redondear } from "../lib/redondeo";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  /** Con qué se abre: ?proveedor=, ?albaranes= y ?pedidos= con uno o varios documentos separados por comas, ?conceptos= con los que se han seleccionado de un acreedor, ?rectifica= con la factura que corrige o ?devoluciones= con las del proveedor que abona. */
  consulta: URLSearchParams;
  /** El documento del buzón que se registra: la factura se propone con lo que se ha leído de él y se rellena con él a la vista. */
  recibida?: { documento: Recibida; acciones: (propuesta: PropuestaRecibida | null, proveedorId: string) => ReactNode };
  onHecho: (factura: FacturaCompra) => void;
  onCerrar: () => void;
}

const lista = (consulta: URLSearchParams, clave: string) => (consulta.get(clave) ?? "").split(",").filter(Boolean);

/** Vacía las cuotas ajustadas cuando cambia lo que suman las líneas: ya no son las suyas. */
export function useCuotasDeLineas(form: FormularioFacturaCompra, poner: (cambio: Partial<FormularioFacturaCompra>) => void) {
  const { cuotas } = form;
  const suman = queSuma(form.lineas);
  const antes = useRef({ suman, cuotas });
  useEffect(() => {
    const previo = antes.current;
    antes.current = { suman, cuotas };
    // Las que llegan a la vez que las líneas (de un documento recibido) sí son las suyas.
    if (previo.suman !== suman && previo.cuotas === cuotas && Object.keys(cuotas).length > 0) poner({ cuotas: {} });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [suman, cuotas]);
}

/** Una factura de compra nueva: con el proveedor llega lo que tiene por facturar en sus albaranes y pedidos, y se añaden otros artículos o conceptos. */
export function NuevaFacturaCompra({ consulta, recibida, onHecho, onCerrar }: Props) {
  const toast = useToast();
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  /** Quien vende sin tener ficha: solo su nombre. */
  const [sinFicha, setSinFicha] = useState<string | null>(null);
  const [para, setPara] = useState<ParaFacturaCompra | null>(null);
  /** La moneda de los documentos recuperados. */
  const [suMoneda, setSuMoneda] = useState<{ divisa: string; cambio: string } | null>(null);
  const [form, setForm] = useState<FormularioFacturaCompra>(facturaCompraVacia);
  const [ficheros, setFicheros] = useState<File[]>([]);
  const [error, setError] = useState("");
  const [recuperando, setRecuperando] = useState(false);
  const maestros = useMaestrosCompra(true);
  const { impuestos } = useImpuestos(true);
  const tipos = useTiposIvaEmpresa(true);
  const plan = useCuentasDeCompra(true);
  const numeracion = useCampoSerie("fcp_serie", "FacturaCompra", { terceroId: proveedor?.id, centroId: form.centroCosteId });

  /** La retención de la factura que se rectifica. */
  const [irpf, setIrpf] = useState<number | null>(null);
  const [rectificando, setRectificando] = useState(false);
  const { rectifica } = form;
  /** Lo que se propone para el documento recibido. */
  const [propuesta, setPropuesta] = useState<PropuestaRecibida | null>(null);

  const deCambio = form.fechaOperacion || form.fechaFactura;
  const moneda = useMonedaDeVenta(form, deCambio);
  const { dinero } = useDinero();
  const poner = (cambio: Partial<FormularioFacturaCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaFacturaForm[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const articuloDe = useArticulosDeLineas(form.lineas);
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos: SIN_CONCEPTOS, poner, moneda, fecha: deCambio });
  const conDocumentos = form.lineas.some((l) => l.origen || l.devolucion) || !!rectifica?.facturas.some((f) => f.facturaId);
  useMonedaPropuesta((conDocumentos || propuesta) && suMoneda ? { ...suMoneda, obligada: true } : para && { divisa: para.divisa, cambio: "", obligada: false }, { form, poner, cambiarDivisa });
  useCuotasDeLineas(form, poner);

  const documento = documentoPara(proveedor, form.fecha);
  const elegido = !!proveedor || sinFicha !== null;
  const deQuien = { proveedorId: proveedor?.id ?? null, proveedorTexto: proveedor?.nombre ?? sinFicha?.trim() ?? null };
  /** La que expide la empresa se numera y se fecha al registrarla. */
  const suDocumento = documento && { numeroFacturaProveedor: null, fechaFactura: null, fechaOperacion: null };
  const porCalcular = elegido ? facturaPorCalcular(form, deQuien) : null;
  const previsto = usePrevisto<FacturaCompraPrevista>("/compras/facturas/calcular", porCalcular && { ...porCalcular, factura: { ...porCalcular.factura, ...suDocumento } }, (p) => Array.isArray(p?.factura?.lineas));
  const prevista = previsto.prevista?.factura ?? null;

  function recuperadas(r: LineasParaFactura, suyo: ParaFacturaCompra | null) {
    setSuMoneda({ divisa: r.divisa, cambio: r.cambio === null ? "" : String(r.cambio) });
    setForm((f) => ({ ...f, lineas: conLasDeDocumentos(f.lineas, r.lineas, suyo), centroCosteId: f.centroCosteId || (r.centroCosteId ?? ""), formaPagoId: f.formaPagoId || (r.formaPago.id ?? "") }));
  }
  /** Lo que la rectificativa no dice es lo de la factura que corrige. */
  function rectificadas(facturas: FacturaCompra[]) {
    if (facturas.length === 0) return;
    setSuMoneda(monedaDeRectificada(facturas[0]));
    setIrpf(facturas[0].porcentajeIrpf);
    setForm((f) => ({
      ...f, rectifica: { ...(f.rectifica ?? rectificacionVacia()), facturas: [...(f.rectifica?.facturas ?? []), ...facturas.map(rectificadaDe)] }, lineas: f.lineas.filter((l) => !sinUsar(l)),
      centroCosteId: f.centroCosteId || (facturas[0].centroCosteId ?? ""), proveedorNif: f.proveedorNif || (facturas[0].proveedorId ? "" : facturas[0].proveedorNif ?? ""),
    }));
  }
  /** Una rectificativa no factura albaranes ni pedidos, ni una factura abona líneas de otra. */
  const cambiarTipo = (rectificativa: boolean) =>
    setForm((f) => ({ ...f, plazos: null, rectifica: rectificativa ? rectificacionVacia() : null, lineas: f.lineas.filter((l) => (rectificativa ? !l.origen && !l.liquida && !sinUsar(l) : !l.rectifica && !l.devolucion)) }));
  /** Con el proveedor llegan lo habitual en él y lo que tiene por facturar. */
  async function empezar(p: Proveedor, traidas?: LineasParaFactura, conLinea = true) {
    setError("");
    try {
      const suyo = await api.get<ParaFacturaCompra>(`/compras/facturas/nueva?proveedorId=${p.id}`);
      setProveedor(p);
      setSinFicha(null);
      setPara(suyo);
      if (traidas) recuperadas(traidas, suyo);
      else if (conLinea && cuantoPendiente(suyo) === 0) setLineas((antes) => (antes.length > 0 ? antes : [lineaDeFactura()]));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido abrir la factura.");
    }
  }
  function sinFichaDe(nombre: string) {
    setSinFicha(nombre);
    setLineas((antes) => (antes.length > 0 ? antes : [lineaDeFactura()]));
  }
  /** Lo que se lee del documento del buzón y lo que factura del proveedor. Con otro proveedor, sus albaranes son otros. */
  async function proponer(proveedorId?: string) {
    setError("");
    try {
      const p = await api.get<PropuestaRecibida>(`/recepcion/facturas/${recibida!.documento.id}/propuesta${proveedorId ? `?proveedorId=${proveedorId}` : ""}`);
      const [suya, suyo] = p.proveedorId ? await Promise.all([api.get<Proveedor>(`/proveedores/${p.proveedorId}`), api.get<ParaFacturaCompra>(`/compras/facturas/nueva?proveedorId=${p.proveedorId}`)]) : [null, null];
      const facturas = await Promise.all((p.rectificacion?.facturas ?? []).flatMap((f) => (f.id ? [api.get<FacturaCompraAbierta>(`/compras/facturas/${f.id}`).then((x) => x.factura)] : [])));
      setProveedor(suya);
      setSinFicha(null);
      setPara(suyo);
      setSuMoneda({ divisa: p.divisa, cambio: p.lineas.cambio === null ? "" : String(p.lineas.cambio) });
      setIrpf(p.porcentajeIrpf ?? facturas[0]?.porcentajeIrpf ?? null);
      setForm((f) => ({ ...facturaPropuesta(p, suyo, facturas), notasInternas: f.notasInternas }));
      setPropuesta(p);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido leer el documento.");
    }
  }
  const elegirProveedor = (p: Proveedor) => void (recibida ? proponer(p.id) : empezar(p));
  useEffect(() => {
    async function abrir() {
      if (recibida) return proponer();
      const corrige = consulta.get("rectifica");
      if (corrige) {
        const { factura } = await api.get<FacturaCompraAbierta>(`/compras/facturas/${corrige}`);
        if (factura.proveedorId) await empezar(await api.get<Proveedor>(`/proveedores/${factura.proveedorId}`), undefined, false);
        else setSinFicha(factura.proveedorTexto ?? "");
        rectificadas([factura]);
        return;
      }
      const devoluciones = lista(consulta, "devoluciones");
      if (devoluciones.length > 0) {
        const abonos = await Promise.all(devoluciones.map((d) => api.get<AbonoDeDevolucion>(`/compras/devoluciones/${d}/abono`)));
        const facturas = await Promise.all(facturasPorAbonar(abonos).map(async (f) => (await api.get<FacturaCompraAbierta>(`/compras/facturas/${f}`)).factura));
        const { proveedorId, proveedorTexto, divisa } = abonos[0];
        if (proveedorId) await empezar(await api.get<Proveedor>(`/proveedores/${proveedorId}`), undefined, false);
        else setSinFicha(proveedorTexto);
        const { rectifica: suya, lineas } = rectificativaDeDevoluciones(abonos, facturas);
        if (facturas.length > 0) rectificadas(facturas);
        else setSuMoneda({ divisa, cambio: "" });
        setForm((f) => ({ ...f, rectifica: suya, lineas }));
        return;
      }
      const [albaranes, pedidos] = [lista(consulta, "albaranes"), lista(consulta, "pedidos")];
      const apartados = conceptosApartados(consulta.get("conceptos"));
      const pedido = apartados ?? (albaranes.length + pedidos.length > 0 ? { albaranes, pedidos } : null);
      const traidas = pedido ? await api.post<LineasParaFactura>("/compras/facturas/lineas", pedido) : undefined;
      const suProveedor = traidas ? traidas.proveedorId : consulta.get("proveedor");
      if (suProveedor) await empezar(await api.get<Proveedor>(`/proveedores/${suProveedor}`), traidas);
      else if (traidas) {
        recuperadas(traidas, null);
        setSinFicha(traidas.proveedorTexto ?? "");
      }
    }
    void abrir().catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Lo que salía de sus documentos se quita; lo demás se queda, con los precios del otro. */
  function otroProveedor() {
    setPropuesta((p) => p && { ...p, avisos: [], diferencias: [] });
    setProveedor(null);
    setSinFicha(null);
    setPara(null);
    setSuMoneda(null);
    setIrpf(null);
    setForm((f) => ({ ...f, formaPagoId: "", porcentajeIrpf: "", claveRetencion: "", plazos: null, rectifica: f.rectifica && { ...f.rectifica, facturas: [] }, lineas: f.lineas.filter((l) => !l.origen && !l.liquida && !l.rectifica && !l.devolucion) }));
  }

  async function guardar() {
    if (!proveedor && !sinFicha?.trim()) throw new ErrorFicha("Selecciona el proveedor.", "factura");
    const falta = faltaEnFactura(form.lineas, rectifica);
    if (falta) throw new ErrorFicha(falta, "factura");
    const factura = await api.post<FacturaCompra>(recibida ? `/recepcion/facturas/${recibida.documento.id}/registrar` : "/compras/facturas", { ...cuerpoFacturaCompra(form), ...suDocumento, ...deQuien, serie: numeracion.serie });
    // La factura ya está registrada: si un documento no se puede subir, se añade después desde su ficha.
    for (const f of ficheros) {
      await cuerpoAdjuntoFactura(f).then((cuerpo) => api.post(`/compras/facturas/${factura.id}/adjuntos`, cuerpo)).catch((e: Error) => toast(`${f.name}: ${e.message}`, "err"));
    }
    onHecho(factura);
  }

  const conceptos = rectifica || form.lineas.some((l) => l.liquida) ? [] : para?.conceptos ?? [];
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo={recibida ? ["Factura recibida", recibida.documento.numeroFactura].filter(Boolean).join(" ") : rectifica ? "Nueva factura rectificativa de compra" : "Nueva factura de compra"} sigueAbierta textoGuardar="Registrar factura" onCerrar={onCerrar} onGuardar={guardar} acciones={recibida?.acciones(propuesta, proveedor?.id ?? "")}
        lateral={recibida && { titulo: "Documento recibido", contenido: <DocumentoRecibido recibida={propuesta?.recibida ?? recibida.documento} /> }} subtitulo={(proveedor || sinFicha) && <span>{proveedor?.nombre ?? sinFicha}</span>}
        pestanas={[
          {
            id: "factura", titulo: "Factura",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {proveedor ? <ProveedorDocumento proveedor={proveedor} onOtro={otroProveedor} /> : sinFicha !== null ? (
                  <div className="rejilla">
                    <Campo etiqueta="Nombre del proveedor" id="fcp_provtxt" ancho={4}><input id="fcp_provtxt" maxLength={200} autoFocus value={sinFicha} onChange={(e) => setSinFicha(e.target.value)} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={otroProveedor}>Buscar proveedor</button></div>
                  </div>
                ) : recibida && !propuesta ? !error && <p className="muted">Cargando…</p> : (
                  <div className="rejilla">
                    <Campo etiqueta="Proveedor o acreedor" id="fcp_prov" ancho={4}><BuscadorProveedor id="fcp_prov" autoFocus onElegir={elegirProveedor} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => sinFichaDe(propuesta?.proveedor?.nombre ?? "")}>Proveedor sin ficha</button></div>
                    {propuesta?.proveedor && <ProveedorSinFicha leido={propuesta.proveedor} onAlta={(id) => proponer(id)} />}
                  </div>
                )}
                {para?.aviso && <p className="aviso error" role="alert">{para.aviso}</p>}
                {propuesta?.avisos.map((a) => <p key={a} className="aviso" role="note"><span>{a}</span></p>)}
                {elegido && (
                  <>
                    {!conDocumentos && !rectifica && para && (
                      <>
                        <EnCurso uno="Albarán pendiente de facturar" varios="albaranes pendientes de facturar" ruta="/albaranes-compra" documentos={para.albaranes} detalle={(d) => `: ${dinero(d.importe)}`} />
                        <EnCurso uno="Pedido pendiente de facturar" varios="pedidos pendientes de facturar" ruta="/pedidos-compra" documentos={para.pedidos} detalle={(d) => `: ${dinero(d.importe)}`} />
                      </>
                    )}
                    {conceptos.length > 0 && <p className="aviso" role="note"><span>{cuantosConceptos(conceptos.length)} de otras compras y ventas por facturar: {eur(redondear(conceptos.reduce((t, c) => t + c.pendiente, 0)))}</span></p>}
                    <CamposFacturaCompra form={form} poner={poner} maestros={maestros} formaPagoProveedor={para?.formaPago.nombre} documento={documento} sinFicha={!proveedor} divisa={{ moneda, cambiar: cambiarDivisa, fija: conDocumentos }} serie={numeracion.campo}
                      tipo={(
                        <Campo etiqueta="Tipo de documento" id="fcp_tipo">
                          <select id="fcp_tipo" value={rectifica ? "Rectificativa" : "Factura"} onChange={(e) => cambiarTipo(e.target.value === "Rectificativa")}><option value="Factura">Factura</option><option value="Rectificativa">Factura rectificativa</option></select>
                        </Campo>
                      )} />
                    {rectifica && <CamposRectificacion rectifica={rectifica} onCambio={(r) => poner({ rectifica: r })} proveedor={{ id: proveedor?.id ?? null, nombre: proveedor?.nombre ?? sinFicha ?? "" }} conLineas={form.lineas.length > 0} onElegidas={rectificadas} />}
                    <h3 className="seccion-ficha">Líneas</h3>
                    <LineasFacturaCompra lineas={form.lineas} onCambio={setLineas} articuloDe={articuloDe} proveedorId={proveedor?.id ?? ""} fecha={form.fechaFactura} iva={{ proveedor, tipos, impuestos }} centros={maestros.centros} plan={plan}
                      prevista={previsto.alDia ? prevista : null} resta={enNegativo(rectifica)} textoRecuperar={rectifica ? "Líneas de la factura rectificada" : undefined}
                      onRecuperar={rectifica ? (rectifica.facturas.some((f) => f.facturaId) ? () => setRectificando(true) : undefined) : cuantoPendiente(para) > 0 ? () => setRecuperando(true) : undefined} />
                    {propuesta && propuesta.diferencias.length > 0 && <DiferenciasRecibida diferencias={propuesta.diferencias} />}
                    <h3 className="seccion-ficha">Impuestos y retención</h3>
                    <ImpuestosFacturaCompra form={form} poner={poner} prevista={prevista} alDia={previsto.alDia} impuestos={impuestos} porcentajeProveedor={rectifica && irpf !== null ? irpf : para?.porcentajeIrpf} />
                    {previsto.error && <p className="aviso error" role="alert">{previsto.error}</p>}
                    {previsto.alDia && previsto.prevista?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
                  </>
                )}
              </>
            ),
          },
          ...(rectifica && !((prevista?.totalDivisa ?? prevista?.total ?? 0) > 0) ? [] : [{ id: "vencimientos", titulo: "Vencimientos", contenido: <VencimientosEscritos plazos={form.plazos} onCambio={(plazos) => poner({ plazos })} factura={prevista} /> }]),
          { id: "documentos", titulo: "Documentos", contenido: <AdjuntosPorSubir ficheros={ficheros} tipos={TIPOS_ADJUNTO_FACTURA} textoAnadir="Adjuntar la factura" onCambio={setFicheros} /> },
          {
            id: "notas", titulo: "Notas",
            contenido: <div className="rejilla"><Campo etiqueta="Notas internas" id="fcp_notas" ancho={6}><textarea id="fcp_notas" rows={5} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo></div>,
          },
        ]} />
      {rectificando && rectifica && <LineasPorAbonar rectifica={rectifica} puestas={form.lineas} onCerrar={() => setRectificando(false)} onAnadir={(nuevas) => { setLineas((antes) => [...antes.filter((l) => !sinUsar(l)), ...nuevas]); setRectificando(false); }} />}
      {recuperando && para && (
        <RecuperarParaFactura para={para} puestas={form.lineas} divisa={conDocumentos ? form.divisa : undefined} moneda={form} onCerrar={() => setRecuperando(false)} onRecuperar={(r) => { recuperadas(r, para); setRecuperando(false); }} />
      )}
    </ContextoMoneda.Provider>
  );
}

/** En una factura de compra los conceptos adicionales son líneas. */
export const SIN_CONCEPTOS = { lista: [], cambiar: () => undefined };
