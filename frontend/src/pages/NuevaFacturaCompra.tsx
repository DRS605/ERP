import { useEffect, useRef, useState, type SetStateAction } from "react";
import { AdjuntosPorSubir } from "../components/Adjuntos";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposFacturaCompra } from "../components/DatosFacturaCompra";
import { EnCurso } from "../components/DocumentoLeido";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { ImpuestosFacturaCompra } from "../components/ImpuestosFacturaCompra";
import { LineasFacturaCompra, useCuentasDeCompra } from "../components/LineasFacturaCompra";
import { VencimientosEscritos } from "../components/PagoFacturaCompra";
import { RecuperarParaFactura } from "../components/RecuperarParaFactura";
import { useCampoSerie } from "../components/SelectorSerie";
import { api } from "../lib/cliente";
import { conceptosApartados, cuantosConceptos } from "../lib/conceptosAcreedor";
import { documentoPara } from "../lib/documentosCompra";
import {
  conLasDeDocumentos, cuantoPendiente, cuerpoAdjuntoFactura, cuerpoFacturaCompra, facturaCompraVacia, facturaPorCalcular, faltaEnFactura, lineaDeFactura, queSuma, TIPOS_ADJUNTO_FACTURA, type FacturaCompra, type FacturaCompraPrevista,
  type FormularioFacturaCompra, type LineaFacturaForm, type LineasParaFactura, type ParaFacturaCompra,
} from "../lib/facturasCompra";
import { eur } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { ContextoMoneda, useDinero, useMonedaDeVenta, useMonedaPropuesta } from "../lib/moneda";
import { useArticulosDeLineas } from "../lib/pedidosCompra";
import { usePrevisto } from "../lib/previsto";
import { redondear } from "../lib/redondeo";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  /** Con qué se abre: ?proveedor=, ?albaranes= y ?pedidos= con uno o varios documentos separados por comas, o ?conceptos= con los que se han seleccionado de un acreedor. */
  consulta: URLSearchParams;
  onHecho: (factura: FacturaCompra) => void;
  onCerrar: () => void;
}

const lista = (consulta: URLSearchParams, clave: string) => (consulta.get(clave) ?? "").split(",").filter(Boolean);

/** Vacía las cuotas ajustadas cuando cambia lo que suman las líneas: ya no son las suyas. */
export function useCuotasDeLineas(form: FormularioFacturaCompra, poner: (cambio: Partial<FormularioFacturaCompra>) => void) {
  const suman = queSuma(form.lineas);
  const antes = useRef(suman);
  useEffect(() => {
    if (antes.current === suman) return;
    antes.current = suman;
    if (Object.keys(form.cuotas).length > 0) poner({ cuotas: {} });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [suman]);
}

/** Una factura de compra nueva: con el proveedor llega lo que tiene por facturar en sus albaranes y pedidos, y se añaden otros artículos o conceptos. */
export function NuevaFacturaCompra({ consulta, onHecho, onCerrar }: Props) {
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

  const deCambio = form.fechaOperacion || form.fechaFactura;
  const moneda = useMonedaDeVenta(form, deCambio);
  const { dinero } = useDinero();
  const poner = (cambio: Partial<FormularioFacturaCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaFacturaForm[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const articuloDe = useArticulosDeLineas(form.lineas);
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos: SIN_CONCEPTOS, poner, moneda, fecha: deCambio });
  const conDocumentos = form.lineas.some((l) => l.origen);
  useMonedaPropuesta(conDocumentos && suMoneda ? { ...suMoneda, obligada: true } : para && { divisa: para.divisa, cambio: "", obligada: false }, { form, poner, cambiarDivisa });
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
  /** Con el proveedor llegan lo habitual en él y lo que tiene por facturar. */
  async function empezar(p: Proveedor, traidas?: LineasParaFactura) {
    setError("");
    try {
      const suyo = await api.get<ParaFacturaCompra>(`/compras/facturas/nueva?proveedorId=${p.id}`);
      setProveedor(p);
      setSinFicha(null);
      setPara(suyo);
      if (traidas) recuperadas(traidas, suyo);
      else if (cuantoPendiente(suyo) === 0) setLineas((antes) => (antes.length > 0 ? antes : [lineaDeFactura()]));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido abrir la factura.");
    }
  }
  function sinFichaDe(nombre: string) {
    setSinFicha(nombre);
    setLineas((antes) => (antes.length > 0 ? antes : [lineaDeFactura()]));
  }
  useEffect(() => {
    async function abrir() {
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
    setProveedor(null);
    setSinFicha(null);
    setPara(null);
    setSuMoneda(null);
    setForm((f) => ({ ...f, formaPagoId: "", porcentajeIrpf: "", claveRetencion: "", plazos: null, lineas: f.lineas.filter((l) => !l.origen && !l.liquida) }));
  }

  async function guardar() {
    if (!proveedor && !sinFicha?.trim()) throw new ErrorFicha("Selecciona el proveedor.", "factura");
    const falta = faltaEnFactura(form.lineas);
    if (falta) throw new ErrorFicha(falta, "factura");
    const factura = await api.post<FacturaCompra>("/compras/facturas", { ...cuerpoFacturaCompra(form), ...suDocumento, ...deQuien, serie: numeracion.serie });
    // La factura ya está registrada: si un documento no se puede subir, se añade después desde su ficha.
    for (const f of ficheros) {
      await cuerpoAdjuntoFactura(f).then((cuerpo) => api.post(`/compras/facturas/${factura.id}/adjuntos`, cuerpo)).catch((e: Error) => toast(`${f.name}: ${e.message}`, "err"));
    }
    onHecho(factura);
  }

  const conceptos = form.lineas.some((l) => l.liquida) ? [] : para?.conceptos ?? [];
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo="Nueva factura de compra" sigueAbierta textoGuardar="Registrar factura" onCerrar={onCerrar} onGuardar={guardar} subtitulo={(proveedor || sinFicha) && <span>{proveedor?.nombre ?? sinFicha}</span>}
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
                ) : (
                  <div className="rejilla">
                    <Campo etiqueta="Proveedor o acreedor" id="fcp_prov" ancho={4}><BuscadorProveedor id="fcp_prov" autoFocus onElegir={(p) => void empezar(p)} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => sinFichaDe("")}>Proveedor sin ficha</button></div>
                  </div>
                )}
                {para?.aviso && <p className="aviso error" role="alert">{para.aviso}</p>}
                {elegido && (
                  <>
                    {!conDocumentos && para && (
                      <>
                        <EnCurso uno="Albarán pendiente de facturar" varios="albaranes pendientes de facturar" ruta="/albaranes-compra" documentos={para.albaranes} detalle={(d) => `: ${dinero(d.importe)}`} />
                        <EnCurso uno="Pedido pendiente de facturar" varios="pedidos pendientes de facturar" ruta="/pedidos-compra" documentos={para.pedidos} detalle={(d) => `: ${dinero(d.importe)}`} />
                      </>
                    )}
                    {conceptos.length > 0 && <p className="aviso" role="note"><span>{cuantosConceptos(conceptos.length)} de otras compras y ventas por facturar: {eur(redondear(conceptos.reduce((t, c) => t + c.pendiente, 0)))}</span></p>}
                    <CamposFacturaCompra form={form} poner={poner} maestros={maestros} formaPagoProveedor={para?.formaPago.nombre} documento={documento} sinFicha={!proveedor} divisa={{ moneda, cambiar: cambiarDivisa, fija: conDocumentos }} serie={numeracion.campo} />
                    <h3 className="seccion-ficha">Líneas</h3>
                    <LineasFacturaCompra lineas={form.lineas} onCambio={setLineas} articuloDe={articuloDe} proveedorId={proveedor?.id ?? ""} fecha={form.fechaFactura} iva={{ proveedor, tipos, impuestos }} centros={maestros.centros} plan={plan}
                      prevista={previsto.alDia ? prevista : null} onRecuperar={cuantoPendiente(para) > 0 ? () => setRecuperando(true) : undefined} />
                    <h3 className="seccion-ficha">Impuestos y retención</h3>
                    <ImpuestosFacturaCompra form={form} poner={poner} prevista={prevista} alDia={previsto.alDia} impuestos={impuestos} porcentajeProveedor={para?.porcentajeIrpf} />
                    {previsto.error && <p className="aviso error" role="alert">{previsto.error}</p>}
                    {previsto.alDia && previsto.prevista?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
                  </>
                )}
              </>
            ),
          },
          { id: "vencimientos", titulo: "Vencimientos", contenido: <VencimientosEscritos plazos={form.plazos} onCambio={(plazos) => poner({ plazos })} factura={prevista} /> },
          { id: "documentos", titulo: "Documentos", contenido: <AdjuntosPorSubir ficheros={ficheros} tipos={TIPOS_ADJUNTO_FACTURA} textoAnadir="Adjuntar la factura" onCambio={setFicheros} /> },
          {
            id: "notas", titulo: "Notas",
            contenido: <div className="rejilla"><Campo etiqueta="Notas internas" id="fcp_notas" ancho={6}><textarea id="fcp_notas" rows={5} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo></div>,
          },
        ]} />
      {recuperando && para && (
        <RecuperarParaFactura para={para} puestas={form.lineas} divisa={conDocumentos ? form.divisa : undefined} moneda={form} onCerrar={() => setRecuperando(false)} onRecuperar={(r) => { recuperadas(r, para); setRecuperando(false); }} />
      )}
    </ContextoMoneda.Provider>
  );
}

/** En una factura de compra los conceptos adicionales son líneas. */
export const SIN_CONCEPTOS = { lista: [], cambiar: () => undefined };
