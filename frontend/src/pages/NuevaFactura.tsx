import { useEffect, useMemo, useRef, useState, type SetStateAction } from "react";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { CampoAlmacen, CampoCentro, CampoComercial, CamposEnvio, CamposNotas, useMaestrosVenta } from "../components/CabeceraVenta";
import { CampoDivisa } from "../components/CampoDivisa";
import { CobroFacturaNueva } from "../components/CobroFacturaNueva";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { EnCurso } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { CampoSerie } from "../components/SelectorSerie";
import { LineasVenta } from "../components/LineasVenta";
import { RecuperarLineas } from "../components/RecuperarLineas";
import { TotalesPrevistos } from "../components/TotalesPrevistos";
import { conPropuesta, laDelCliente, NINGUNO } from "../lib/cabeceraVenta";
import { cargoEscrito, leerCargosDeArticulos, useCargosDocumento, type DatosCargo } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import {
  avisoFacturasSeparadas, avisoVariosMeses, cabeceraCopiada, copiaDeFactura, cuerpoFinal, cuerpoLineaFactura, cuerpoPrevio, documentosDe, faltaEnFactura, formularioNuevaVacio, pagosDistintos, propuestaDeFactura,
  recuperadasDeAnulada, seCalcula, sinPropuesta, useFacturaPrevista, type ControlPrevista, type FacturaNuevaPrevista, type FormularioNueva, type ParaFactura,
} from "../lib/facturaNueva";
import { EURO } from "../lib/divisas";
import { enSuMoneda, faltaPorRepartir, type Factura } from "../lib/facturas";
import { useImpuestos } from "../lib/impuestos";
import { conRecuperadas, ivaDeLinea, lineaRecuperada, lineasPorCalcular, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { ContextoMoneda, dineroEn, useCambioDeDivisa, useDinero, useMonedaDeVenta, useMonedaQueToca } from "../lib/moneda";
import type { ClientePagador } from "../lib/pagadorVenta";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import { useSeriesElegibles } from "../lib/series";
import type { Actividad, Cliente } from "../lib/tipos";

/** La que se acaba de hacer: emitida o, si por su importe tiene que verla otra persona, pendiente de que la apruebe. */
export type FacturaHecha = Pick<Factura, "id" | "numeroCompleto" | "estado" | "total" | "divisa" | "enDivisa">;

interface Props {
  /** Con qué se abre: ?cliente=, ?albaran= (uno o varios, separados por comas), ?pedido= o ?presupuesto= con lo que se factura, o ?copia= con la factura que se repite. */
  consulta: URLSearchParams;
  onHecha: (factura: FacturaHecha) => void;
  onCerrar: () => void;
}
/** De qué se puede empezar, y dónde se lee de quién es. */
const DE_DONDE = { albaran: "/albaranes-venta", pedido: "/pedidos-venta", presupuesto: "/presupuestos", copia: "/facturas" };

/** Una factura nueva: lo entregado en sus albaranes, lo que se entrega con ella de sus pedidos y presupuestos y lo que se añada del catálogo o a mano. Sus importes los calcula el servidor a la vez que se escribe. */
export function NuevaFactura({ consulta, onHecha, onCerrar }: Props) {
  const riesgo = useControlRiesgo();
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [para, setPara] = useState<ParaFactura | null>(null);
  const [form, setForm] = useState<FormularioNueva>(formularioNuevaVacio);
  const [copiada, setCopiada] = useState<{ numero: string; recuperada: boolean } | null>(null);
  const [error, setError] = useState("");
  const [recuperando, setRecuperando] = useState(false);
  /** El cliente del que se venía, si lo suyo se factura a este otro. */
  const [recibe, setRecibe] = useState("");
  const [actividades, setActividades] = useState<Actividad[]>([]);
  const maestros = useMaestrosVenta(true);
  const elegibles = useSeriesElegibles("Factura", { terceroId: cliente?.id, centroId: form.centroCosteId });
  const { impuestos } = useImpuestos(true);
  const tiposIva = useTiposIvaEmpresa(true);
  const ivaRegimen = useMemo(() => ivaDelRegimen(cliente?.regimenIva, tiposIva), [cliente, tiposIva]);
  const direcciones = useDireccionesEnvio(cliente?.sujetoId);
  useEffect(() => void api.get<Actividad[]>("/actividades/visibles?area=Ventas").then((l) => setActividades(Array.isArray(l) ? l : [])).catch(() => undefined), []);

  const poner = (cambio: Partial<FormularioNueva>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  // El cambio es el del día de la operación, que es cuando se devenga el impuesto.
  const diaDelCambio = form.fechaOperacion || form.fechaEmision;
  const moneda = useMonedaDeVenta(form, diaDelCambio);
  const { dinero } = dineroEn(form.divisa);
  const cargos = useCargosDocumento({ clienteId: cliente?.id ?? "", lineas: lineasPorCalcular(form.lineas, suIva), fecha: form.fechaEmision, esFactura: true, recargoEquivalencia: form.recargo, moneda });
  const documentos = useMemo(() => para?.documentos ?? [], [para]);
  const cambiarDivisa = useCambioDeDivisa({ form, poner: (cambio) => poner({ ...cambio, plazos: null }), setLineas, cargos, moneda, fecha: diaDelCambio });
  useMonedaQueToca({ form, documentos, delPagador: cliente && !consulta.get("copia") ? cliente.divisa ?? EURO : null, poner, cambiarDivisa });

  /** Con el cliente llegan lo habitual en él y todo lo que se le puede facturar. */
  async function empezar(c: Cliente, pedidos: string[] = []): Promise<ParaFactura | null> {
    setError("");
    if (c.esPotencial) {
      setError(`${c.nombre} es un cliente potencial: solo admite presupuestos.`);
      return null;
    }
    try {
      const suyo = await api.get<ParaFactura>(`/facturas/nueva?clienteId=${c.id}`);
      const suyos = (suyo.documentos ?? []).filter((x) => pedidos.includes(x.id));
      const impedimentos = suyos.map((d) => d.impedimento).filter(Boolean);
      if (suyos.length < pedidos.length) setError(pedidos.length === 1 ? "El documento no tiene cantidades pendientes de facturar." : "Alguno de los documentos no tiene cantidades pendientes de facturar.");
      else if (impedimentos.length > 0) setError(impedimentos.join(" "));
      setPara(suyo);
      setCliente(c);
      setForm((f) => ({
        ...f, irpf: String(suyo.porcentajeIrpf ?? 0), prontoPago: String(suyo.descuentoProntoPago ?? 0), recargo: !!suyo.recargoEquivalencia,
        lineas: conRecuperadas(f.lineas, suyos.filter((d) => !d.impedimento).flatMap((d) => d.lineas.map((l) => lineaRecuperada(d, l)))),
      }));
      return suyo;
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido abrir la factura.");
      return null;
    }
  }
  useEffect(() => {
    async function abrir() {
      const de = (Object.keys(DE_DONDE) as (keyof typeof DE_DONDE)[]).find((k) => consulta.get(k));
      const cuales = de ? consulta.get(de)!.split(",") : [];
      // La factura va a quien lo paga, que puede no ser quien lo recibe.
      const suyoDe = de && await api.get<{ clienteId: string; facturarAId?: string | null }>(`${DE_DONDE[de]}/${cuales[0]}`);
      const suCliente = suyoDe ? suyoDe.facturarAId ?? suyoDe.clienteId : consulta.get("cliente");
      if (!suCliente) return;
      const c = await api.get<Cliente>(`/clientes/${suCliente}`);
      if (de !== "copia") return void (await empezar(c, cuales));
      const [suya, deSiempre] = await Promise.all([api.get<Factura>(`/facturas/${consulta.get("copia")}`), api.get<DatosCargo[]>(`/ventas/cargos/cliente/${c.id}`).catch(() => [])]);
      const f = enSuMoneda(suya);
      const suyo = await empezar(c);
      if (!suyo) return;
      const recuperadas = recuperadasDeAnulada(f, suyo.documentos ?? []);
      const conEllas = recuperadas.size === 0 ? null
        : await api.post<FacturaNuevaPrevista>("/facturas/prever", { clienteId: c.id, formaPagoId: NINGUNO, lineas: [...recuperadas.values()].map((l) => cuerpoLineaFactura(l, (x) => x.codigoIva)) }).catch(() => null);
      const deArticulos = await leerCargosDeArticulos(`/ventas/cargos/cliente/${c.id}/articulos?`, [...new Set(f.lineas.flatMap((l) => l.productoId ?? []))]).catch(() => ({}));
      const { lineas, cargos: suyosAparte } = copiaDeFactura(f, Array.isArray(deSiempre) ? deSiempre : [], recuperadas, conEllas ? [...conEllas.anadidas.map((a) => a.descripcion), ...(conEllas.suplidos ?? []).map((s) => s.concepto)] : undefined, deArticulos);
      setCopiada({ numero: f.numeroCompleto, recuperada: recuperadas.size > 0 });
      poner({ ...cabeceraCopiada(f), lineas });
      if (suyosAparte.length > 0) cargos.cambiar((antes) => [...antes, ...suyosAparte.map(cargoEscrito)]);
    }
    abrir().catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Lo que salía de sus documentos se quita; los artículos sueltos se quedan, con los precios del otro cliente. */
  function otroCliente() {
    setRecibe("");
    setCliente(null);
    setPara(null);
    setForm((f) => ({ ...f, plazos: null, cuentaId: null, actividadId: "", sinCargosFijosDe: [], lineas: f.lineas.filter((l) => !l.origen).map((l) => (l.aMano ? l : { ...l, tarifa: undefined })) }));
  }

  /** Lo de este cliente se le factura a otro: la factura se hace para él, y sus documentos incluyen los de este. */
  async function alQueLoPaga(quien: ClientePagador, delQueVengo: string) {
    const c = await api.get<Cliente>(`/clientes/${quien.id}`);
    otroCliente();
    if (await empezar(c)) setRecibe(delQueVengo);
  }

  // La cabecera propuesta cambia con los documentos que se recuperan: se pone donde no se haya escrito otra cosa.
  const suyos = [...new Set(form.lineas.map((l) => l.origen?.id ?? ""))].join();
  const suyas = form.lineas.map((l) => l.origen?.lineaId ?? "").join();
  const propuesta = useMemo(() => (para ? propuestaDeFactura(para, form.lineas, form.fechaEmision) : sinPropuesta(form.fechaEmision)), [para, suyos, suyas, form.fechaEmision]); // eslint-disable-line react-hooks/exhaustive-deps
  const anterior = useRef(propuesta);
  useEffect(() => {
    const antes = anterior.current;
    anterior.current = propuesta;
    setForm((f) => conPropuesta<FormularioNueva, typeof propuesta>(f, antes, propuesta));
  }, [propuesta]);
  const eligePago = !!para && !form.formaPagoId && pagosDistintos(documentosDe(form.lineas, documentos), para.propuesta.formaPago);

  // Cómo queda, mientras se escribe.
  const seFacturan = form.lineas.filter(seCalcula);
  const conCargos = cargos.cuerpo(seFacturan);
  const cuerpo = cliente && seFacturan.length > 0
    ? { ...cuerpoPrevio(cliente.id, { ...form, lineas: seFacturan }, suIva, eligePago), ...conCargos, cargos: conCargos.cargos.map((c) => ({ ...c, concepto: c.concepto || "Sin nombre" })) } : null;
  const previa = useFacturaPrevista(cuerpo);
  const { prevista } = previa;
  const deSusDocumentos = form.lineas.map((l) => { const n = seFacturan.indexOf(l) + 1; return n > 0 ? (prevista?.anadidas ?? []).filter((a) => a.deSuDocumento && a.deLinea === n) : []; });

  async function emitir() {
    if (!cliente) throw new ErrorFicha("Selecciona el cliente de facturación.", "factura");
    const falta = faltaEnFactura(form.lineas);
    if (falta) throw new ErrorFicha(falta, "factura");
    const entera = { ...cuerpoPrevio(cliente.id, form, suIva, eligePago), ...cargos.cuerpo(), ...cuerpoFinal(form) };
    // Si acaba de cambiar algo, se calcula de nuevo: se emite por lo que hay escrito.
    const total = previa.alDia && prevista ? prevista.total : (await api.post<FacturaNuevaPrevista>("/facturas/prever", { ...entera, vencimientos: null })).total;
    if (!form.periodoDesde !== !form.periodoHasta) throw new ErrorFicha("Indica las dos fechas del periodo facturado, o ninguna.", "notas");
    if (form.plazos?.some((p) => !p.fecha)) throw new ErrorFicha("Indica la fecha de cada vencimiento.", "cobro");
    if (form.plazos && faltaPorRepartir(form.plazos, total) !== 0) throw new ErrorFicha(`Los vencimientos tienen que sumar ${dinero(total)}.`, "cobro");
    try {
      await riesgo.ejecutar((cabeceras) => api.post<FacturaHecha>("/facturas", { ...entera, totalPrevisto: total }, cabeceras), onHecha);
    } catch (e) {
      previa.repetir();
      throw e;
    }
  }

  const sinTraer = documentos.filter((d) => d.tipo === "Albarán" && !form.lineas.some((l) => l.origen?.id === d.id));
  const actividadHabitual = actividades.find((a) => a.id === para?.actividadNegocioId)?.nombre;
  const avisos = [para && avisoFacturasSeparadas(para.facturas, form.lineas, documentos), avisoVariosMeses(form.lineas, documentos)].filter(Boolean);
  const cabecera = { form, poner, maestros };
  // Sin «Guardar» ni su atajo: emitirla no tiene vuelta atrás y se hace pulsando su botón.
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo="Nueva factura" soloLectura onCerrar={onCerrar} onGuardar={() => undefined} principal={{ texto: prevista?.necesitaAprobacion ? "Solicitar aprobación" : "Emitir factura", onHacer: emitir }}
        subtitulo={cliente && <><span>{cliente.nombre}</span>{prevista && <span className={previa.alDia ? undefined : "calculando"}>· {dinero(prevista.total)}</span>}</>}
        pestanas={[
          {
            id: "factura", titulo: "Factura",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {cliente ? (
                  <p className="elegido-documento">
                    <span>Cliente</span> <strong><Enlace a={`/clientes/${cliente.id}`}>{cliente.nombre}</Enlace></strong> <span className="mono">{cliente.codigo}</span>
                    <button type="button" className="btn small ghost" onClick={otroCliente}>Cambiar</button>
                  </p>
                ) : (
                  <div className="rejilla"><Campo etiqueta="Cliente" id="fn_cliente" ancho={4}><BuscadorCliente id="fn_cliente" autoFocus onElegir={(c) => void empezar(c)} /></Campo></div>
                )}
                {cliente && para?.facturarA && (
                  <p className="aviso" role="note">
                    <span>Las entregas a {cliente.nombre} se facturan a {para.facturarA.nombre}.</span>
                    <button type="button" className="btn small secondary" onClick={() => void alQueLoPaga(para.facturarA!, cliente.id).catch((e: Error) => setError(e.message))}>Facturar a {para.facturarA.nombre}</button>
                  </p>
                )}
                {cliente && (
                  <>
                    <EnCurso uno="1 albarán sin facturar" varios="albaranes sin facturar" ruta="/albaranes" documentos={sinTraer.map((d) => ({ ...d, referencia: d.referencia ?? null }))} detalle={(d) => `: ${dineroEn(d.divisa).dinero(d.total)}`} />
                    <div className="rejilla">
                      <Campo etiqueta="Fecha de la factura" id="fn_emision"><input id="fn_emision" type="date" value={form.fechaEmision} onChange={(e) => poner({ fechaEmision: e.target.value })} /></Campo>
                      <Campo etiqueta="Fecha de la operación" id="fn_operacion"><input id="fn_operacion" type="date" max={form.fechaEmision} value={form.fechaOperacion} onChange={(e) => poner({ fechaOperacion: e.target.value })} /></Campo>
                      <Campo etiqueta="Pedido o referencia del cliente" id="fn_suya"><input id="fn_suya" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
                      <Campo etiqueta="Forma de pago" id="dv_pago">
                        {/* Con otra forma de pago vence otro día y puede ingresarse en otra cuenta. */}
                        <SelectorMaestro id="dv_pago" valor={form.formaPagoId} opciones={maestros.formasPago} onCambio={(formaPagoId) => poner({ formaPagoId, plazos: null, cuentaId: null })} vacioTexto={eligePago ? "Selecciona la forma de cobro" : laDelCliente(para?.propuesta.formaPago?.nombre)} />
                      </Campo>
                      <CampoSerie id="fn_serie" elegibles={elegibles} valor={form.serie} onCambio={(serie) => poner({ serie })} />
                      <CampoDivisa {...cabecera} divisa={{ moneda, cambiar: cambiarDivisa, fija: form.lineas.some((l) => l.origen) }} />
                      <CampoComercial {...cabecera} />
                      {actividades.length > 0 && <Campo etiqueta="Actividad" id="fn_actividad"><SelectorMaestro id="fn_actividad" valor={form.actividadId} opciones={actividades} onCambio={(actividadId) => poner({ actividadId })} vacioTexto={para?.actividadNegocioId ? laDelCliente(actividadHabitual) : "Sin actividad"} /></Campo>}
                      <CampoCentro {...cabecera} />
                      <CampoAlmacen {...cabecera} />
                    </div>
                    <h3 className="seccion-ficha">Líneas a facturar</h3>
                    {copiada && <p className="aviso" role="note"><span>Copia de la {copiada.numero}{copiada.recuperada ? ": las líneas de albaranes, pedidos y presupuestos se han recuperado de nuevo." : ", con precios actuales."}</span></p>}
                    {avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
                    <LineasVenta documento="factura" lineas={form.lineas} onCambio={setLineas} clienteId={cliente.id} fecha={form.fechaEmision} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen} conRecargo={form.recargo}
                      cargos={cargos} deSusDocumentos={deSusDocumentos} onRecuperar={documentos.length > 0 ? () => setRecuperando(true) : undefined} textoRecuperar={`Recuperar de sus albaranes, pedidos y presupuestos (${documentos.length})`}
                      pie={<ComoQueda previa={previa} form={form} poner={poner} recargoFijo={!!para?.recargoEquivalencia} errorCargos={cargos.error} />} />
                  </>
                )}
              </>
            ),
          },
          { id: "cobro", titulo: "Vencimientos y cobro", contenido: <CobroFacturaNueva form={form} poner={poner} prevista={prevista} /> },
          { id: "envio", titulo: "Envío", contenido: <CamposEnvio {...cabecera} direcciones={direcciones ?? []} /> },
          { id: "notas", titulo: "Periodo y notas", contenido: (
            <>
              <h3 className="seccion-ficha">Periodo facturado</h3>
              <div className="rejilla">
                <Campo etiqueta="Desde" id="fn_desde"><input id="fn_desde" type="date" value={form.periodoDesde} onChange={(e) => poner({ periodoDesde: e.target.value })} /></Campo>
                <Campo etiqueta="Hasta" id="fn_hasta"><input id="fn_hasta" type="date" min={form.periodoDesde} value={form.periodoHasta} onChange={(e) => poner({ periodoHasta: e.target.value })} /></Campo>
              </div>
              <h3 className="seccion-ficha">Notas</h3>
              <CamposNotas form={form} poner={poner} salen="en la factura" />
            </>
          ) },
        ]} />
      {recuperando && (
        <RecuperarLineas para="factura" recibe={recibe} documentos={documentos} puestas={form.lineas} divisa={form.divisa} onCerrar={() => setRecuperando(false)} onRecuperar={(nuevas) => { setLineas((antes) => conRecuperadas(antes, nuevas)); setRecuperando(false); }} />
      )}
      {riesgo.dialogo}
    </ContextoMoneda.Provider>
  );
}

/** Lo que se le descuenta o se le retiene, los cargos de sus documentos y lo que suma todo, como lo calcula el servidor. */
function ComoQueda({ previa: { prevista: p, error, alDia }, form, poner, recargoFijo, errorCargos }: {
  previa: ControlPrevista;
  form: FormularioNueva;
  poner: (cambio: Partial<FormularioNueva>) => void;
  /** El cliente está en recargo de equivalencia: no se le puede quitar. */
  recargoFijo: boolean;
  errorCargos: string;
}) {
  const { dinero } = useDinero();
  const cobrar = (documentoId: string, si: boolean) => poner({ sinCargosFijosDe: si ? form.sinCargosFijosDe.filter((x) => x !== documentoId) : [...form.sinCargosFijosDe, documentoId] });
  return (
    <>
      {p?.cargosFijos.map((c) => (
        <label key={c.documentoId} className="casilla">
          <input type="checkbox" checked={!form.sinCargosFijosDe.includes(c.documentoId)} onChange={(e) => cobrar(c.documentoId, e.target.checked)} />
          Cobrar ahora {c.conceptos.join(", ")} del {c.tipo} {c.numero}: {dinero(c.importe)}
        </label>
      ))}
      <div className="rejilla ajustes-factura">
        <Campo etiqueta="Descuento por pronto pago, %" id="fn_pronto"><input id="fn_pronto" type="number" step="any" min={0} max={100} className="num" value={form.prontoPago} onChange={(e) => poner({ prontoPago: e.target.value })} /></Campo>
        <Campo etiqueta="Retención de IRPF, %" id="fn_irpf"><input id="fn_irpf" type="number" step="any" min={0} max={100} className="num" value={form.irpf} onChange={(e) => poner({ irpf: e.target.value })} /></Campo>
        <div className="campo ancho-2 casilla-campo"><label className="casilla"><input type="checkbox" checked={form.recargo} disabled={recargoFijo} onChange={(e) => poner({ recargo: e.target.checked })} />Recargo de equivalencia</label></div>
      </div>
      {error && error !== errorCargos && <p className="aviso error" role="alert">{error}</p>}
      {p?.impedimento && <p className="aviso error" role="alert">{p.impedimento}</p>}
      {p?.necesitaAprobacion && <p className="aviso" role="note">Requiere aprobación por su importe. No se emitirá hasta entonces.</p>}
      {p?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      <TotalesPrevistos previa={p} alDia={alDia} error={error} />
    </>
  );
}
