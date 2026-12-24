import { useEffect, useMemo, useState, type ReactNode, type SetStateAction } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { CampoAlmacen, CampoCentro, useMaestrosVenta, type MaestrosVenta } from "../components/CabeceraVenta";
import { CampoDivisa } from "../components/CampoDivisa";
import { DireccionEnvio, useDireccionesEnvio } from "../components/DireccionEnvio";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { RevisarPeriodicas } from "../components/RevisarPeriodicas";
import { TotalesPrevistos } from "../components/TotalesPrevistos";
import { laDelCliente, NINGUNO } from "../lib/cabeceraVenta";
import { cargoEscrito, cuerpoCargo, useCargosDocumento, type CargoVenta } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { INCOTERMS, PORTES } from "../lib/comercioExterior";
import { EURO } from "../lib/divisas";
import { situacionFactura, type FacturaEnLista } from "../lib/facturas";
import {
  copiaDePeriodica, cuantasVan, cuerpoPeriodica, diasPosibles, ESTADOS_PERIODICA, faltaEnPeriodica, formularioDePeriodica, formularioPeriodicaVacio, llevaMarcas, MARCAS, nombreCuota, nombrePeriodicidad, periodoDeCuota,
  PERIODICIDADES, periodosDe, seCalcula, SIN_INCOTERM, sonLosDeSiempre, type Cuota, type FacturaPeriodica, type FormularioPeriodica, type ParaPeriodica, type PeriodicaEmitida, type PeriodicaPrevista,
  type Periodicidad, type PeriodoFacturado, type RevisionPrecios,
} from "../lib/facturasPeriodicas";
import { eur, fecha, fechaHora, tantoPorCiento } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { useImpuestos } from "../lib/impuestos";
import { ivaDeLinea, lineasPorCalcular, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { ContextoMoneda, dineroEn, useCambioDeDivisa, useMonedaDeVenta, useMonedaQueToca } from "../lib/moneda";
import { usePrevisto } from "../lib/previsto";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import { useIr } from "../lib/ruta";
import { useSeriesDeFactura } from "../lib/series";
import { sesion } from "../lib/sesion";
import type { Actividad, Cliente, CondicionPortes } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  /** Null: una nueva. */
  id: string | null;
  /** Con qué se abre una nueva: ?cliente=, o ?copia= con la que se repite. */
  consulta: URLSearchParams;
  onCerrar: () => void;
  onCreada: (r: FacturaPeriodica) => void;
  onCambio: () => void;
}
type Poner = (cambio: Partial<FormularioPeriodica>) => void;
type Dialogo = "emitir" | "saltar" | "borrar" | "revisar" | { facturar: Cuota } | { descartar: Cuota[] };

const suyosDe = (r: FacturaPeriodica) => (r.cargos ? r.cargos.map((c) => cuerpoCargo(cargoEscrito(c))) : null);

/** Una factura que se repite: qué lleva, cada cuánto sale, hasta cuándo, cómo cambian sus precios y lo que ha salido de ella. */
export function FichaFacturaPeriodica({ id, consulta, onCerrar, onCreada, onCambio }: Props) {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("factura.emitir");
  const [guardada, setGuardada] = useState<FacturaPeriodica | null>(null);
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [para, setPara] = useState<ParaPeriodica | null>(null);
  const [form, setForm] = useState<FormularioPeriodica>(formularioPeriodicaVacio);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [actividades, setActividades] = useState<Actividad[]>([]);
  const maestros = useMaestrosVenta(true);
  const { impuestos } = useImpuestos(true);
  const tiposIva = useTiposIvaEmpresa(true);
  // La plantilla guarda el IVA de cada línea: el del régimen del cliente se aplica al emitir cada factura.
  const ivaRegimen = useMemo(() => ivaDelRegimen(cliente?.regimenIva, tiposIva), [cliente, tiposIva]);
  useEffect(() => void api.get<Actividad[]>("/actividades/visibles?area=Ventas").then((l) => setActividades(Array.isArray(l) ? l : [])).catch(() => undefined), []);

  const poner: Poner = (cambio) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const hoy = hoyIso();
  // Los precios son los del día en que sale; el cambio de la moneda, el de hoy: el de cada factura será el de su día.
  const diaDePrecios = form.proxima > hoy ? form.proxima : hoy;
  const moneda = useMonedaDeVenta(form, hoy);
  const { dinero } = dineroEn(form.divisa);
  const conRecargo = !!para?.recargoEquivalencia;
  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  const cargos = useCargosDocumento({ clienteId: cliente?.id ?? "", lineas: lineasPorCalcular(form.lineas, suIva), fecha: diaDePrecios, esFactura: true, recargoEquivalencia: conRecargo, moneda });
  const cambiarDivisa = useCambioDeDivisa({ form, poner, setLineas, cargos, moneda, fecha: hoy });
  useMonedaQueToca({ form, documentos: [], delPagador: cliente && !id && !consulta.get("copia") ? cliente.divisa ?? EURO : null, poner, cambiarDivisa });

  const ponerCargos = (r: FacturaPeriodica) => (r.cargos ? cargos.empezar(r.clienteId, r.cargos as CargoVenta[]) : cargos.empezar("", []));
  /** Se ve como ha quedado guardada. */
  function alDia(r: FacturaPeriodica) {
    setGuardada(r);
    setForm(formularioDePeriodica(r));
    ponerCargos(r);
    onCambio();
  }
  const delCliente = (clienteId: string) => api.get<ParaPeriodica>(`/facturas-recurrentes/nueva?clienteId=${clienteId}`);
  async function empezar(c: Cliente) {
    setError("");
    if (c.esPotencial) return setError(`${c.nombre} es un cliente potencial: solo se le hacen presupuestos.`);
    try {
      const suyo = await delCliente(c.id);
      setPara(suyo);
      setCliente(c);
      poner({ irpf: String(suyo.porcentajeIrpf ?? 0) });
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido empezar.");
    }
  }
  useEffect(() => {
    async function abrir() {
      const copia = consulta.get("copia");
      if (!id && !copia) {
        const suyo = consulta.get("cliente");
        return suyo ? void (await empezar(await api.get<Cliente>(`/clientes/${suyo}`))) : undefined;
      }
      const r = await api.get<FacturaPeriodica>(`/facturas-recurrentes/${id ?? copia}`);
      // Si el cliente ya no está, se ve igual: solo faltan sus datos de siempre.
      const [c, suyo] = await Promise.all([api.get<Cliente>(`/clientes/${r.clienteId}`), delCliente(r.clienteId).catch(() => null)]);
      setPara(suyo);
      setCliente(c);
      setForm(id ? formularioDePeriodica(r) : copiaDePeriodica(r));
      ponerCargos(r);
      if (id) setGuardada(r);
    }
    abrir().catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Los artículos se quedan, con los precios del otro cliente. */
  function otroCliente() {
    setCliente(null);
    setPara(null);
    setForm((f) => ({ ...f, actividadId: "", lineas: f.lineas.map((l) => (l.aMano && !l.segunTarifa ? l : { ...l, tarifa: undefined })) }));
  }

  const escritos = cargos.cuerpo().cargos;
  const cargosSuyos = sonLosDeSiempre(escritos, cargos.deSiempre) ? null : escritos;
  const clienteId = cliente?.id ?? "";
  const entera = cuerpoPeriodica(clienteId, form, cargosSuyos);
  const cambiada = puede && !!guardada && JSON.stringify(entera) !== JSON.stringify(cuerpoPeriodica(guardada.clienteId, formularioDePeriodica(guardada), suyosDe(guardada)));

  // Cómo sale la próxima y cuándo tocan las demás, mientras se escribe.
  const seFacturan = form.lineas.filter(seCalcula);
  const cuerpo = puede && cliente && seFacturan.length > 0 && form.proxima
    ? { ...cuerpoPeriodica(clienteId, { ...form, nombre: form.nombre.trim() || "Sin nombre", lineas: seFacturan }, cargosSuyos?.map((c) => ({ ...c, concepto: c.concepto || "Sin nombre" })) ?? null) } : null;
  const previa = usePrevisto<PeriodicaPrevista>(`/facturas-recurrentes/prever${id ? `?id=${id}` : ""}`, cuerpo, (p) => Array.isArray(p?.calendario));
  const { prevista } = previa;

  async function guardar(): Promise<FacturaPeriodica> {
    if (!cliente) throw new ErrorFicha("Elige a quién se factura.", "factura");
    const falta = faltaEnPeriodica(form);
    if (falta) throw new ErrorFicha(falta.mensaje, falta.pestana);
    if (!guardada) {
      const r = await api.post<FacturaPeriodica>("/facturas-recurrentes", entera);
      onCreada(r);
      return r;
    }
    const r = await api.put<FacturaPeriodica>(`/facturas-recurrentes/${guardada.id}`, entera);
    alDia(r);
    toast("Factura periódica guardada.", "ok");
    return r;
  }
  /** Lo escrito se guarda antes de hacer nada con ella: sale lo que se ve. */
  const antes = (que: Dialogo) => async () => { if (cambiada) await guardar(); setDialogo(que); };
  const siSePuede = (hacer: () => Promise<void>) => () => void hacer().catch((e: Error) => toast(e.message, "err"));
  const hacer = (que: string, datos: object | undefined, mensaje: string) => async () => {
    if (cambiada) await guardar();
    alDia(await api.post<FacturaPeriodica>(`/facturas-recurrentes/${guardada!.id}/${que}`, datos));
    toast(mensaje, "ok");
    setDialogo(null);
  };
  async function emitir(numero?: number) {
    const hecha = await api.post<PeriodicaEmitida>(`/facturas-recurrentes/${guardada!.id}/emitir`, numero ? { numero } : undefined);
    setDialogo(null);
    toast(`Factura ${hecha.numero} emitida.`, "ok");
    hecha.avisos?.forEach((a) => toast(a, "err"));
    alDia(await api.get<FacturaPeriodica>(`/facturas-recurrentes/${guardada!.id}`));
  }
  async function borrar() {
    await api.del(`/facturas-recurrentes/${guardada!.id}`);
    toast("Factura periódica borrada.", "ok");
    onCambio();
    onCerrar();
  }

  const titulo = guardada?.nombre || (id ? "Factura periódica" : "Nueva factura periódica");
  if (id && !guardada) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo={titulo} pestanas={[{ id: "factura", titulo: "Qué se factura", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }

  const r = guardada;
  const sinSalir = !r || (r.ultimaCuota === 0 && r.facturasGeneradas === 0);
  const enMarcha = r?.estado === "Activa";
  const cabecera = { form, poner, maestros };
  const leer = (contenido: ReactNode) => (puede ? contenido : <fieldset className="sin-marco" disabled>{contenido}</fieldset>);
  const marcas = MARCAS.filter((m) => (!m.conPeriodo || form.periodo !== "Ninguno") && (!m.conTotal || form.termina === "veces"));
  const textos = form.lineas.map((l) => { const i = seFacturan.indexOf(l); return i < 0 ? undefined : prevista?.textos[i]; });
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo={titulo} sigueAbierta soloLectura={!puede} textoGuardar={r ? undefined : "Crear"} onCerrar={onCerrar} onGuardar={async () => void (await guardar())} inicial={consulta.get("pestana") ?? undefined}
        principal={puede && r?.toca ? { texto: `Emitir la del ${fecha(r.toca.fecha)}`, onHacer: antes("emitir") } : undefined}
        subtitulo={cliente && (
          <>
            <span>{cliente.nombre}</span><span>· {nombrePeriodicidad(form.periodicidad)}</span>
            {r && <span className={`pill ${ESTADOS_PERIODICA[r.estado].clase}`}>{ESTADOS_PERIODICA[r.estado].nombre}</span>}
            {r?.estado === "Activa" && <span>· la próxima, el {fecha(r.proximaEmision)}</span>}
          </>
        )}
        acciones={puede && r && (
          <>
            {sinSalir && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("borrar")}>Borrar</button>}
            {enMarcha && <button type="button" className="btn small terciario" onClick={siSePuede(hacer("estado", { activa: false }, "Pausada: no se factura nada hasta que se reanude."))}>Pausar</button>}
            {r.estado === "Pausada" && <button type="button" className="btn small terciario" onClick={siSePuede(hacer("estado", { activa: true }, "Vuelve a facturarse."))}>Reanudar</button>}
            {enMarcha && <button type="button" className="btn small terciario" onClick={siSePuede(antes("saltar"))}>Saltar la próxima</button>}
            {r.estado !== "Terminada" && r.lineas.some((l) => !l.segunTarifa) && <button type="button" className="btn small terciario" onClick={siSePuede(antes("revisar"))}>Revisar los precios</button>}
            {ir && <button type="button" className="btn small terciario" onClick={() => ir(`/facturas-recurrentes/nuevo?copia=${r.id}`)}>Duplicar</button>}
            {enMarcha && !r.toca && <button type="button" className="btn small secondary" onClick={siSePuede(antes("emitir"))}>Emitir la próxima ya</button>}
          </>
        )}
        pestanas={[
          {
            id: "factura", titulo: "Qué se factura",
            contenido: leer(
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {r && <div className="avisos-ficha"><LoQuePasa periodica={r} puede={puede} onRevisar={siSePuede(antes("revisar"))} /></div>}
                {cliente ? (
                  <p className="elegido-documento">
                    <span>Cliente</span> <strong><Enlace a={`/clientes/${cliente.id}`}>{cliente.nombre}</Enlace></strong> <span className="mono">{cliente.codigo}</span>
                    {puede && sinSalir && <button type="button" className="btn small ghost" onClick={otroCliente}>Cambiar</button>}
                  </p>
                ) : (
                  <div className="rejilla"><Campo etiqueta="Cliente" id="fp_cliente" ancho={4}><BuscadorCliente id="fp_cliente" autoFocus onElegir={(c) => void empezar(c)} /></Campo></div>
                )}
                {cliente && (
                  <>
                    <CamposRepeticion form={form} poner={poner} nueva={sinSalir} />
                    <h3 className="seccion-ficha">Lo que se factura cada vez</h3>
                    {!!prevista?.atrasadas && (
                      <p className="aviso" role="note">{prevista.atrasadas === 1 ? "Ya habría tocado otra antes, que queda sin facturar" : `Ya habrían tocado otras ${prevista.atrasadas} antes, que quedan sin facturar`}. Después se {prevista.atrasadas === 1 ? "puede" : "pueden"} facturar o descartar.</p>
                    )}
                    <LineasVenta documento="periodica" lineas={form.lineas} onCambio={setLineas} clienteId={clienteId} fecha={diaDePrecios} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen} conRecargo={conRecargo}
                      cargos={cargos} periodica={{ marcas: puede ? marcas : [], textos }}
                      pie={<ComoSale previa={previa} form={form} poner={poner} para={para} errorCargos={cargos.error} />} />
                  </>
                )}
              </>,
            ),
          },
          { id: "calendario", titulo: "Calendario y precios", contenido: leer(<Calendario form={form} poner={poner} previa={prevista} dinero={dinero} />) },
          {
            id: "emision", titulo: "Emisión y cobro",
            contenido: leer(
              <EmisionYCobro {...cabecera} para={para} actividades={actividades} periodica={r} divisa={<CampoDivisa {...cabecera} divisa={{ moneda, cambiar: cambiarDivisa }} />} />,
            ),
          },
          { id: "envio", titulo: "Envío", contenido: leer(<Envio {...cabecera} para={para} sujetoId={cliente?.sujetoId} />) },
          { id: "notas", titulo: "Referencia y notas", contenido: leer(<Notas form={form} poner={poner} prevista={prevista} delCliente={cliente?.observacionesDocumentos} />) },
          ...(r ? [{
            id: "facturas", titulo: r.sinFacturar.length > 0 ? `Facturas e historial (${r.sinFacturar.length})` : "Facturas e historial",
            contenido: <Historial periodica={r} puede={puede} onFacturar={(c) => setDialogo({ facturar: c })} onDescartar={(cs) => setDialogo({ descartar: cs })} />,
          }] : []),
        ]} />
      {r && dialogo === "emitir" && <Emitir periodica={r} cuota={r.toca} prevista={prevista} onAceptar={() => emitir()} onCancelar={() => setDialogo(null)} />}
      {r && typeof dialogo === "object" && dialogo && "facturar" in dialogo && (
        <Confirmacion titulo={`Facturar la del ${fecha(dialogo.facturar.fecha)}`} textoAceptar="Emitir la factura" onAceptar={() => emitir(dialogo.facturar.numero)} onCancelar={() => setDialogo(null)}>
          Sale una factura con fecha de hoy{dialogo.facturar.desde ? ` por el periodo ${periodoDeCuota(dialogo.facturar)}` : ""}. Una vez emitida solo se puede anular o rectificar.
        </Confirmacion>
      )}
      {r && typeof dialogo === "object" && dialogo && "descartar" in dialogo && (
        <Confirmacion titulo={dialogo.descartar.length === 1 ? `No facturar la del ${fecha(dialogo.descartar[0].fecha)}` : `No facturar esas ${dialogo.descartar.length}`} textoAceptar="Descartar" peligro onCancelar={() => setDialogo(null)}
          onAceptar={hacer("descartar", { numeros: dialogo.descartar.map((c) => c.numero) }, dialogo.descartar.length === 1 ? "Descartada." : "Descartadas.")}>
          Lo de {dialogo.descartar.length === 1 ? "ese periodo" : "esos periodos"} no se le cobra al cliente desde aquí. Queda apuntado en el historial.
        </Confirmacion>
      )}
      {r && dialogo === "saltar" && (
        <Confirmacion titulo={`Saltar la del ${fecha(r.toca?.fecha ?? r.proximaEmision)}`} textoAceptar="Saltarla" onAceptar={hacer("saltar", undefined, "Saltada.")} onCancelar={() => setDialogo(null)}>
          No se factura esa vez y se pasa a la siguiente.{r.maximoFacturas ? ` Siguen siendo ${r.maximoFacturas} facturas: acaba una vez más tarde.` : ""}
        </Confirmacion>
      )}
      {r && dialogo === "borrar" && (
        <Confirmacion titulo={`Borrar «${r.nombre}»`} textoAceptar="Borrar" peligro onAceptar={borrar} onCancelar={() => setDialogo(null)}>Todavía no ha salido ninguna factura de ella. Se borra del todo.</Confirmacion>
      )}
      {r && dialogo === "revisar" && (
        <RevisarPeriodicas periodicas={[r]} onCerrar={() => setDialogo(null)} onHecho={(mensaje) => {
          setDialogo(null);
          toast(mensaje, "ok");
          void api.get<FacturaPeriodica>(`/facturas-recurrentes/${r.id}`).then(alDia).catch((e: Error) => toast(e.message, "err"));
        }} />
      )}
    </ContextoMoneda.Provider>
  );
}

/** Lo que hay que saber al abrirla. */
function LoQuePasa({ periodica: r, puede, onRevisar }: { periodica: FacturaPeriodica; puede: boolean; onRevisar: () => void }) {
  const varias = r.sinFacturar.length;
  return (
    <>
      {r.ultimoFallo && <p className="aviso error" role="alert">{r.toca ? `La del ${fecha(r.toca.fecha)} no se ha podido emitir` : "La última vez no se pudo emitir"}: {r.ultimoFallo} {r.emisionAutomatica && r.toca && "Se vuelve a intentar cada hora."}</p>}
      {!r.ultimoFallo && r.toca && <p className="aviso" role="note">Toca emitir la del {fecha(r.toca.fecha)}.{r.emisionAutomatica && " Sale sola en la próxima hora."}</p>}
      {r.tocaRevisar && (
        <p className="aviso" role="note">
          <span>El {fecha(r.proximaRevision)} toca revisar sus precios. Mientras no se diga cuánto cambian, se factura con los de ahora.</span>
          {puede && <button type="button" className="btn small secondary" onClick={onRevisar}>Revisarlos</button>}
        </p>
      )}
      {varias > 0 && <p className="aviso" role="note">{varias === 1 ? `Quedó sin facturar la del ${fecha(r.sinFacturar[0].fecha)}` : `Quedaron ${varias} sin facturar`}: en «Facturas e historial» se {varias === 1 ? "factura o se descarta" : "facturan o se descartan"}.</p>}
    </>
  );
}

/** Cómo se llama, cada cuánto sale y qué periodo cubre. */
function CamposRepeticion({ form, poner, nueva }: { form: FormularioPeriodica; poner: Poner; nueva: boolean }) {
  const dias = diasPosibles(form.proxima, form.periodicidad, form.diaDelMes);
  return (
    <div className="rejilla">
      <Campo etiqueta="Nombre" id="fp_nombre" ancho={4} obligatorio><input id="fp_nombre" maxLength={120} value={form.nombre} onChange={(e) => poner({ nombre: e.target.value })} /></Campo>
      <Campo etiqueta="Cada cuánto" id="fp_cada">
        <select id="fp_cada" value={form.periodicidad} onChange={(e) => poner({ periodicidad: e.target.value as Periodicidad, diaDelMes: "" })}>{PERIODICIDADES.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
      <Campo etiqueta={nueva ? "Primera factura" : "Próxima factura"} id="fp_proxima" obligatorio><input id="fp_proxima" type="date" value={form.proxima} onChange={(e) => poner({ proxima: e.target.value, diaDelMes: "" })} /></Campo>
      {dias.length > 0 && (
        <Campo etiqueta="Qué día del mes" id="fp_dia"><select id="fp_dia" value={form.diaDelMes} onChange={(e) => poner({ diaDelMes: e.target.value })}>{dias.map((d) => <option key={d.valor} value={d.valor}>{d.nombre}</option>)}</select></Campo>
      )}
      <Campo etiqueta="Periodo que se factura" id="fp_periodo">
        <select id="fp_periodo" value={form.periodo} onChange={(e) => poner({ periodo: e.target.value as PeriodoFacturado })}>{periodosDe(form.periodicidad).map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
    </div>
  );
}

/** Lo que se le descuenta o se le retiene y lo que suma la próxima. */
function ComoSale({ previa: { prevista: p, error, alDia }, form, poner, para, errorCargos }: {
  previa: ReturnType<typeof usePrevisto<PeriodicaPrevista>>;
  form: FormularioPeriodica;
  poner: Poner;
  para: ParaPeriodica | null;
  errorCargos: string;
}) {
  const f = p?.factura;
  return (
    <>
      <div className="rejilla ajustes-factura">
        <Campo etiqueta="Descuento por pronto pago, %" id="fp_pronto">
          <input id="fp_pronto" type="number" step="any" min={0} max={100} className="num" value={form.prontoPago} onChange={(e) => poner({ prontoPago: e.target.value })} />
          {!form.prontoPago.trim() && para && <span className="dato-menor">{para.descuentoProntoPago ? `El del cliente: ${tantoPorCiento(para.descuentoProntoPago)}` : "El del cliente: no tiene"}</span>}
        </Campo>
        <Campo etiqueta="Retención de IRPF, %" id="fp_irpf"><input id="fp_irpf" type="number" step="any" min={0} max={100} className="num" value={form.irpf} onChange={(e) => poner({ irpf: e.target.value })} /></Campo>
      </div>
      {error && error !== errorCargos && <p className="aviso error" role="alert">{error}</p>}
      {f?.impedimento && <p className="aviso error" role="alert">{f.impedimento}</p>}
      {f?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      {p?.cuota && <p className="nota-totales">{nombreCuota(p.cuota)}, quedaría así:</p>}
      {!(p && !f) && <TotalesPrevistos previa={f} alDia={alDia} error={error} />}
    </>
  );
}

/** Hasta cuándo, cómo cambian los precios y las doce siguientes. */
function Calendario({ form, poner, previa: p, dinero }: { form: FormularioPeriodica; poner: Poner; previa: PeriodicaPrevista | null; dinero: (n: number) => string }) {
  const conPeriodo = form.periodo !== "Ninguno";
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Cuándo termina" id="fp_termina">
          <select id="fp_termina" value={form.termina} onChange={(e) => poner({ termina: e.target.value as FormularioPeriodica["termina"] })}>
            <option value="nunca">Hasta que se pare</option><option value="fecha">En una fecha</option><option value="veces">Tras unas cuantas facturas</option>
          </select>
        </Campo>
        {form.termina === "fecha" && <Campo etiqueta="Último día" id="fp_fin" obligatorio><input id="fp_fin" type="date" min={form.proxima} value={form.fechaFin} onChange={(e) => poner({ fechaFin: e.target.value })} /></Campo>}
        {form.termina === "veces" && <Campo etiqueta="Cuántas facturas son en total" id="fp_veces" obligatorio><input id="fp_veces" type="number" min={1} step={1} className="num" value={form.veces} onChange={(e) => poner({ veces: e.target.value })} /></Campo>}
      </div>
      <h3 className="seccion-ficha">Revisión de precios</h3>
      <div className="rejilla">
        <Campo etiqueta="Cada año" id="fp_revision">
          <select id="fp_revision" value={form.revision} onChange={(e) => poner({ revision: e.target.value as RevisionPrecios })}>
            <option value="Ninguna">No cambian</option><option value="Porcentaje">Cambian siempre lo mismo</option><option value="Avisar">Avisar para decir cuánto cambian</option>
          </select>
        </Campo>
        {form.revision === "Porcentaje" && <Campo etiqueta="Cuánto suben, %" id="fp_sube" obligatorio><input id="fp_sube" type="number" step="any" className="num" value={form.revisionPorcentaje} onChange={(e) => poner({ revisionPorcentaje: e.target.value })} /></Campo>}
        {form.revision !== "Ninguna" && <Campo etiqueta="La primera, desde el" id="fp_desde" obligatorio><input id="fp_desde" type="date" value={form.proximaRevision} onChange={(e) => poner({ proximaRevision: e.target.value })} /></Campo>}
      </div>
      {form.revision !== "Ninguna" && form.lineas.some((l) => l.segunTarifa) && <p className="nota-totales">Lo que lleva el precio del día no se revisa: cambia cuando cambia su tarifa.</p>}
      <h3 className="seccion-ficha">Las siguientes</h3>
      {!p ? <p className="vacio-ficha">Se ven al poner lo que se factura.</p> : p.calendario.length === 0 ? <p className="vacio-ficha">No queda ninguna por salir.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-calendario" aria-label="Las siguientes facturas">
            <thead><tr><th className="num">N.º</th><th>Sale el</th>{conPeriodo && <th>Periodo</th>}<th className="num">Sin impuestos</th><th /></tr></thead>
            <tbody>
              {p.calendario.map((c) => (
                <tr key={c.numero}>
                  <td data-titulo="N.º" className="num">{c.numero}</td>
                  <td data-titulo="Sale el">{fecha(c.fecha)}</td>
                  {conPeriodo && <td data-titulo="Periodo">{periodoDeCuota(c)}</td>}
                  <td data-titulo="Sin impuestos" className="num">{dinero(c.importe)}</td>
                  <td>{c.cambianPrecios && <span className="pill info">Precios nuevos</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}

/** Quién la emite y a quién se avisa, y cómo se cobra. */
function EmisionYCobro({ form, poner, maestros, para, actividades, periodica: r, divisa }: {
  form: FormularioPeriodica;
  poner: Poner;
  maestros: MaestrosVenta;
  para: ParaPeriodica | null;
  actividades: Actividad[];
  periodica: FacturaPeriodica | null;
  divisa: ReactNode;
}) {
  const series = useSeriesDeFactura(form.proxima);
  const propuesta = para?.propuesta;
  const suyo = maestros.comerciales.find((c) => c.id === propuesta?.comercialId)?.nombre;
  const usuarios = para?.usuarios ?? [];
  // Quien la llevaba y ya no está sigue a la vista hasta que se elija a otra persona.
  const seFue = r?.responsableId && form.responsableId === r.responsableId && !usuarios.some((u) => u.id === r.responsableId);
  const actividadHabitual = actividades.find((a) => a.id === para?.actividadNegocioId)?.nombre;
  return (
    <>
      <div className="rejilla">
        <div className="campo ancho-6 casilla-campo">
          <label className="casilla"><input type="checkbox" checked={form.emisionAutomatica} onChange={(e) => poner({ emisionAutomatica: e.target.checked })} />Se emite sola el día que toca</label>
          <label className="casilla"><input type="checkbox" checked={form.enviarPorCorreo} onChange={(e) => poner({ enviarPorCorreo: e.target.checked })} />Se manda al cliente por correo al emitirla</label>
        </div>
        <Campo etiqueta="A quién se avisa" id="fp_responsable">
          <select id="fp_responsable" value={form.responsableId ?? "yo"} onChange={(e) => poner({ responsableId: e.target.value === "yo" ? null : e.target.value })}>
            {!r && <option value="yo">A quien la da de alta</option>}
            <option value="">A nadie</option>
            {seFue && <option value={r.responsableId!}>{r.responsableNombre}</option>}
            {usuarios.map((u) => <option key={u.id} value={u.id}>{u.nombre}</option>)}
          </select>
        </Campo>
      </div>
      <h3 className="seccion-ficha">Cobro y datos de la factura</h3>
      <div className="rejilla">
        <Campo etiqueta="Forma de pago" id="dv_pago"><SelectorMaestro id="dv_pago" valor={form.formaPagoId} opciones={maestros.formasPago} onCambio={(formaPagoId) => poner({ formaPagoId })} vacioTexto={laDelCliente(propuesta?.formaPago?.nombre)} /></Campo>
        {(series.length > 1 || form.serie) && (
          <Campo etiqueta="Serie" id="fp_serie">
            <select id="fp_serie" value={form.serie} onChange={(e) => poner({ serie: e.target.value })}>
              <option value="">La del cliente</option>
              {[...new Set([...series, ...(form.serie ? [form.serie] : [])])].map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </Campo>
        )}
        {divisa}
        <Campo etiqueta="Comercial" id="dv_comercial">
          <SelectorMaestro id="dv_comercial" valor={form.comercialId} opciones={[{ id: NINGUNO, nombre: "Sin comercial" }, ...maestros.comerciales]} onCambio={(comercialId) => poner({ comercialId })} vacioTexto={elDelCliente(suyo)} />
        </Campo>
        {actividades.length > 0 && <Campo etiqueta="Actividad" id="fp_actividad"><SelectorMaestro id="fp_actividad" valor={form.actividadId} opciones={actividades} onCambio={(actividadId) => poner({ actividadId })} vacioTexto={para?.actividadNegocioId ? laDelCliente(actividadHabitual) : "Sin actividad"} /></Campo>}
        <CampoCentro form={form} poner={poner} maestros={maestros} />
        <CampoAlmacen form={form} poner={poner} maestros={maestros} />
      </div>
    </>
  );
}
const elDelCliente = (nombre: string | null | undefined) => (nombre ? `El del cliente · ${nombre}` : "El del cliente");

function Envio({ form, poner, maestros, para, sujetoId }: { form: FormularioPeriodica; poner: Poner; maestros: MaestrosVenta; para: ParaPeriodica | null; sujetoId?: string | null }) {
  const direcciones = useDireccionesEnvio(sujetoId);
  const propuesta = para?.propuesta;
  const suyo = maestros.transportistas.find((t) => t.id === propuesta?.transportistaId)?.nombre;
  return (
    <div className="rejilla">
      <Campo etiqueta="Dirección de envío" id="dv_dir" ancho={6}><DireccionEnvio id="dv_dir" valor={form.direccionEnvio} direcciones={direcciones ?? []} onCambio={(direccionEnvio) => poner({ direccionEnvio })} /></Campo>
      <Campo etiqueta="Transportista" id="dv_transp">
        <SelectorMaestro id="dv_transp" valor={form.transportistaId} opciones={[{ id: NINGUNO, nombre: "Sin transportista" }, ...maestros.transportistas]} onCambio={(transportistaId) => poner({ transportistaId })} vacioTexto={elDelCliente(suyo)} />
      </Campo>
      <Campo etiqueta="Portes" id="dv_portes">
        <select id="dv_portes" value={form.portes} onChange={(e) => poner({ portes: e.target.value as CondicionPortes | "" })}>
          <option value="">Los del cliente{propuesta && propuesta.portes !== "NoAplica" ? ` · ${PORTES.find((x) => x.valor === propuesta.portes)?.nombre}` : ""}</option>
          {PORTES.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
        </select>
      </Campo>
      <Campo etiqueta="Incoterm" id="dv_incoterm">
        <select id="dv_incoterm" value={form.incoterm} onChange={(e) => poner({ incoterm: e.target.value })}>
          <option value="">{elDelCliente(propuesta?.incoterm)}</option>
          <option value={SIN_INCOTERM}>Sin Incoterm</option>
          {INCOTERMS.map((i) => <option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>)}
        </select>
      </Campo>
    </div>
  );
}

function Notas({ form, poner, prevista, delCliente }: { form: FormularioPeriodica; poner: Poner; prevista: PeriodicaPrevista | null; delCliente?: string | null }) {
  return (
    <div className="rejilla">
      <Campo etiqueta="Su número de pedido, contrato o referencia" id="fp_suya" ancho={4}>
        <input id="fp_suya" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} />
        {llevaMarcas(form.referencia) && prevista?.referencia && <span className="dato-menor">En la próxima: «{prevista.referencia}»</span>}
      </Campo>
      <div className="campo ancho-6 casilla-campo">
        <label className="casilla"><input type="checkbox" checked={form.observacionesDelCliente} onChange={(e) => poner({ observacionesDelCliente: e.target.checked })} />Salen las observaciones de la ficha del cliente</label>
        {form.observacionesDelCliente && <span className="dato-menor">{delCliente ? `Ahora: «${delCliente}»` : "Ahora no tiene ninguna."}</span>}
      </div>
      {!form.observacionesDelCliente && (
        <Campo etiqueta="Observaciones que salen en la factura" id="dv_obs" ancho={6}>
          <textarea id="dv_obs" rows={4} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} />
          {llevaMarcas(form.observaciones) && prevista?.observaciones && <span className="dato-menor">En la próxima: «{prevista.observaciones}»</span>}
        </Campo>
      )}
      <Campo etiqueta="Notas internas" id="dv_notas" ancho={6}><textarea id="dv_notas" rows={4} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo>
    </div>
  );
}

/** Qué se va a emitir y qué queda atrás. */
function Emitir({ periodica: r, cuota, prevista, onAceptar, onCancelar }: { periodica: FacturaPeriodica; cuota: Cuota | null; prevista: PeriodicaPrevista | null; onAceptar: () => Promise<void>; onCancelar: () => void }) {
  const { dinero } = dineroEn(r.divisa);
  const cual = cuota ?? prevista?.cuota ?? null;
  const quedan = cuota ? cuota.numero - r.ultimaCuota - 1 : 0;
  const total = prevista?.factura?.total ?? r.total;
  return (
    <Confirmacion titulo={cual ? `Emitir la del ${fecha(cual.fecha)}` : `Emitir «${r.nombre}»`} textoAceptar="Emitir la factura" onAceptar={onAceptar} onCancelar={onCancelar}>
      Sale una factura a {r.clienteNombre} con fecha de hoy, por {dinero(total)}{cual?.desde ? `, del periodo ${periodoDeCuota(cual)}` : ""}.{!cuota && " Aún no tocaba: la siguiente será la de después."}
      {quedan > 0 && (quedan === 1 ? " La anterior queda sin facturar, y después se factura o se descarta." : ` Las ${quedan} anteriores quedan sin facturar, y después se facturan o se descartan.`)}
      {r.enviarPorCorreo && " Se le manda por correo."} Una vez emitida solo se puede anular o rectificar.
    </Confirmacion>
  );
}

/** Lo que quedó sin facturar, las facturas que han salido y lo que ha pasado con ella. */
function Historial({ periodica: r, puede, onFacturar, onDescartar }: { periodica: FacturaPeriodica; puede: boolean; onFacturar: (c: Cuota) => void; onDescartar: (cs: Cuota[]) => void }) {
  const [facturas, setFacturas] = useState<FacturaEnLista[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<{ facturas: FacturaEnLista[] }>(`/facturas/lista?recurrenteId=${r.id}`).then((l) => vigente && setFacturas(l?.facturas ?? [])).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [r.id, r.facturasGeneradas]);
  const conPeriodo = r.sinFacturar.some((c) => c.desde);
  return (
    <>
      {r.sinFacturar.length > 0 && (
        <>
          <h3 className="seccion-ficha">Quedaron sin facturar</h3>
          <table className="tabla-ficha tabla-compensaciones" aria-label="Quedaron sin facturar">
            <thead><tr><th className="num">N.º</th><th>Tocaba el</th>{conPeriodo && <th>Periodo</th>}{puede && <th />}</tr></thead>
            <tbody>
              {r.sinFacturar.map((c) => (
                <tr key={c.numero}>
                  <td data-titulo="N.º" className="num">{c.numero}</td>
                  <td data-titulo="Tocaba el">{fecha(c.fecha)}</td>
                  {conPeriodo && <td data-titulo="Periodo">{periodoDeCuota(c)}</td>}
                  {puede && (
                    <td className="acciones-fila">
                      <button type="button" className="btn small secondary" onClick={() => onFacturar(c)}>Facturar</button>
                      <button type="button" className="btn small terciario" onClick={() => onDescartar([c])}>Descartar</button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
          {puede && r.sinFacturar.length > 1 && <button type="button" className="btn small terciario" onClick={() => onDescartar(r.sinFacturar)}>Descartarlas todas</button>}
        </>
      )}
      <h3 className="seccion-ficha">Facturas{r.facturasGeneradas > 0 && ` (${cuantasVan({ ultimaCuota: r.facturasGeneradas, maximoFacturas: r.maximoFacturas })})`}</h3>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {facturas?.length === 0 && <p className="vacio-ficha">Todavía no ha salido ninguna.</p>}
      {!!facturas?.length && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Facturas que han salido">
            <thead><tr><th>Número</th><th>Fecha</th><th>Situación</th><th className="num">Total</th><th className="num">Por cobrar</th></tr></thead>
            <tbody>
              {facturas.map((f) => {
                const s = situacionFactura(f);
                return (
                  <tr key={f.id}>
                    <td data-titulo="Número"><Enlace a={`/facturas/${f.id}`} className="mono entero">{f.numeroCompleto}</Enlace></td>
                    <td data-titulo="Fecha">{fecha(f.fechaEmision)}</td>
                    <td data-titulo="Situación"><span className={`pill ${s.clase}`}>{s.nombre}</span></td>
                    <td data-titulo="Total" className="num">{f.totalDivisa ? dineroEn(f.divisa).dinero(f.totalDivisa) : eur(f.total)}</td>
                    <td data-titulo="Por cobrar" className="num">{f.pendiente ? eur(f.pendiente) : ""}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <h3 className="seccion-ficha">Lo que ha pasado</h3>
      <ol className="seguimiento" aria-label="Lo que ha pasado">
        {r.sucesos.map((s, i) => (
          <li key={`${s.en}${i}`} className={s.quien ? undefined : "automatico"}>
            <span className="cuando">{fechaHora(s.en)}</span>
            <div><strong>{s.quien ?? "Automático"}</strong><p>{s.texto}{s.facturaId && <> <Enlace a={`/facturas/${s.facturaId}`}>Verla</Enlace></>}</p></div>
          </li>
        ))}
      </ol>
    </>
  );
}
