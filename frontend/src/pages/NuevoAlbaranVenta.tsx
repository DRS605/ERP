import { useEffect, useMemo, useRef, useState, type SetStateAction } from "react";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { ClienteDocumento } from "../components/ClienteDocumento";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { CamposNotas, useMaestrosVenta } from "../components/CabeceraVenta";
import { CamposAlbaran, CamposEnvio } from "../components/DatosAlbaran";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { RecuperarLineas } from "../components/RecuperarLineas";
import { useCampoSerie } from "../components/SelectorSerie";
import { conPropuesta, cuerpoAlbaranNuevo, formularioAlbaranVacio, propuestaDeAlbaran, SIN_PROPUESTA, type AlbaranVenta, type FormularioAlbaran } from "../lib/albaranesVenta";
import { ApiError } from "../lib/api";
import { useCargosDocumento } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { useImpuestos } from "../lib/impuestos";
import { avisoVariosPedidos, conRecuperadas, faltaEnLineas, ivaDeLinea, lineaRecuperada, lineasPorCalcular, type LineaEnAlbaran, type ParaAlbaran } from "../lib/lineasAlbaran";
import { ContextoMoneda, useCambioDeDivisa, useMonedaDeVenta, useMonedaQueToca } from "../lib/moneda";
import { aQuienSeFactura, avisoOtrosPagadores, useCambioDePagador, usePagador } from "../lib/pagadorVenta";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Cliente } from "../lib/tipos";

interface Props {
  /** Con qué se abre: ?cliente=, ?pedido= o ?presupuesto=. */
  consulta: URLSearchParams;
  onHecho: (albaran: AlbaranVenta) => void;
  onCerrar: () => void;
}

/** Un albarán nuevo: se elige el cliente y se añade lo que se entrega, de sus pedidos, de sus presupuestos o del catálogo. */
export function NuevoAlbaranVenta({ consulta, onHecho, onCerrar }: Props) {
  const riesgo = useControlRiesgo();
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [para, setPara] = useState<ParaAlbaran | null>(null);
  const [form, setForm] = useState<FormularioAlbaran>(formularioAlbaranVacio);
  const [error, setError] = useState("");
  const [recuperando, setRecuperando] = useState(false);
  const maestros = useMaestrosVenta(true);
  const { impuestos } = useImpuestos(true);
  const tiposIva = useTiposIvaEmpresa(true);
  const pagador = usePagador(form.facturarAId, cliente, tiposIva, para && { otro: para.propuesta.facturarA, formaPago: para.propuesta.formaPago?.nombre });
  const { ivaRegimen } = pagador;
  const direcciones = useDireccionesEnvio(cliente?.sujetoId);
  const numeracion = useCampoSerie("av_serie", "AlbaranVenta", { terceroId: cliente?.id, centroId: form.centroCosteId });

  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  const moneda = useMonedaDeVenta(form, form.fecha);
  const cargos = useCargosDocumento({ clienteId: cliente?.id ?? "", facturarAId: aQuienSeFactura(form.facturarAId), lineas: lineasPorCalcular(form.lineas, suIva), fecha: form.fecha, moneda });

  const poner = (cambio: Partial<FormularioAlbaran>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));

  const cambiarPagador = useCambioDePagador({ form, poner, setLineas, cargos, cliente, actual: pagador, tiposIva, impuestos });
  const cambiarDivisa = useCambioDeDivisa({ form, poner, setLineas, cargos, moneda, fecha: form.fecha });
  useMonedaQueToca({ form, documentos: para?.documentos ?? [], delPagador: pagador.divisa, poner, cambiarDivisa });

  /** Con el cliente llegan su cabecera habitual y lo que tiene por servir. */
  async function empezar(c: Cliente, documento?: string) {
    setError("");
    if (c.esPotencial) return setError(`${c.nombre} es un cliente potencial: solo se le hacen presupuestos.`);
    try {
      const suyo = await api.get<ParaAlbaran>(`/albaranes-venta/nuevo?clienteId=${c.id}`);
      const d = documento ? suyo.documentos.find((x) => x.id === documento) : undefined;
      if (documento && !d) setError("A ese documento no le queda nada por entregar.");
      setCliente(c);
      setPara(suyo);
      if (d) setLineas((antes) => conRecuperadas(antes, d.lineas.map((l) => lineaRecuperada(d, l))));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido empezar el albarán.");
    }
  }
  useEffect(() => {
    const [pedido, presupuesto, suCliente] = ["pedido", "presupuesto", "cliente"].map((k) => consulta.get(k));
    if (!pedido && !presupuesto && !suCliente) return;
    const deQuien = suCliente ? Promise.resolve(suCliente) : api.get<{ clienteId: string }>(pedido ? `/pedidos-venta/${pedido}` : `/presupuestos/${presupuesto}`).then((d) => d.clienteId);
    deQuien.then((id) => api.get<Cliente>(`/clientes/${id}`)).then((c) => empezar(c, pedido ?? presupuesto ?? undefined)).catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Lo que salía de sus pedidos se quita; los artículos sueltos se quedan, con los precios del otro cliente. */
  function otroCliente() {
    setCliente(null);
    setPara(null);
    setLineas((antes) => antes.filter((l) => !l.origen).map((l) => (l.aMano ? l : { ...l, tarifa: undefined })));
  }

  // La cabecera propuesta cambia con los pedidos que se recuperan: se pone donde no se haya escrito otra cosa.
  const deSusDocumentos = [...new Set(form.lineas.map((l) => l.origen?.id ?? ""))].join();
  const propuesta = useMemo(() => (para ? propuestaDeAlbaran(para, form.lineas, direcciones?.[0] ?? "") : SIN_PROPUESTA), [para, deSusDocumentos, direcciones]); // eslint-disable-line react-hooks/exhaustive-deps
  const anterior = useRef(SIN_PROPUESTA);
  useEffect(() => {
    const antes = anterior.current;
    anterior.current = propuesta;
    setForm((f) => conPropuesta(f, antes, propuesta));
  }, [propuesta]);

  async function guardar() {
    if (!cliente) throw new ErrorFicha("Elige a quién se le entrega.", "albaran");
    const falta = faltaEnLineas(form.lineas);
    if (falta) throw new ErrorFicha(falta, "albaran");
    try {
      await riesgo.ejecutar((cabeceras) => api.post<AlbaranVenta>("/albaranes-venta", { ...cuerpoAlbaranNuevo(cliente.id, form, suIva), ...cargos.cuerpo(), serie: numeracion.serie }, cabeceras), onHecho);
    } catch (e) {
      throw e instanceof ApiError && e.codigo === "albaranventa.fechas" ? new ErrorFicha(e.message, "envio") : e;
    }
  }

  const porRecuperar = para?.documentos.length ?? 0;
  const varios = avisoVariosPedidos(para?.albaranes, form.lineas);
  const otrosPagadores = avisoOtrosPagadores(form.lineas, para?.documentos ?? [], form.facturarAId);
  // Quien quiere todo en un albarán lo sabe al hacerlo de uno de sus pedidos.
  const puestos = new Set(form.lineas.map((l) => l.origen?.id));
  const otros = para?.albaranes === "Juntos" && form.lineas.some((l) => l.origen?.tipo === "Pedido") ? para.documentos.filter((d) => d.tipo === "Pedido" && !puestos.has(d.id)) : [];
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo="Nuevo albarán" sigueAbierta textoGuardar="Hacer el albarán" onCerrar={onCerrar} onGuardar={guardar} subtitulo={cliente && <span>{cliente.nombre}</span>}
        pestanas={[
          {
            id: "albaran", titulo: "Albarán",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {cliente ? <ClienteDocumento cliente={cliente} onOtroCliente={otroCliente} pagador={pagador} onPagador={cambiarPagador} /> : (
                  <div className="rejilla"><Campo etiqueta="Cliente" id="av_cliente" ancho={4}><BuscadorCliente id="av_cliente" autoFocus onElegir={(c) => void empezar(c)} /></Campo></div>
                )}
                {cliente && (
                  <>
                    <CamposAlbaran form={form} poner={poner} maestros={maestros} formaPagoCliente={pagador.formaPago} serie={numeracion.campo} divisa={{ moneda, cambiar: cambiarDivisa, fija: form.lineas.some((l) => l.origen) }} />
                    <h3 className="seccion-ficha">Lo que se entrega</h3>
                    {[varios, otrosPagadores].filter(Boolean).map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
                    {otros.length > 0 && (
                      <p className="aviso" role="note">
                        Este cliente quiere sus pedidos en un solo albarán, y {otros.length === 1 ? `le falta el ${otros[0].numeroCompleto}` : `le faltan otros ${otros.length}`}.{" "}
                        <button type="button" className="enlace" onClick={() => setLineas((antes) => otros.reduce((ls, d) => conRecuperadas(ls, d.lineas.map((l) => lineaRecuperada(d, l))), antes))}>{otros.length === 1 ? "Añadirlo" : "Añadirlos"}</button>
                      </p>
                    )}
                    <LineasVenta lineas={form.lineas} onCambio={setLineas} clienteId={cliente.id} facturarAId={aQuienSeFactura(form.facturarAId)} fecha={form.fecha} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen} conRecargo={pagador.conRecargo} cargos={cargos}
                      onRecuperar={porRecuperar > 0 ? () => setRecuperando(true) : undefined} textoRecuperar={`Recuperar de sus pedidos y presupuestos (${porRecuperar})`} />
                  </>
                )}
              </>
            ),
          },
          { id: "envio", titulo: "Envío", contenido: <CamposEnvio form={form} poner={poner} maestros={maestros} direcciones={direcciones ?? []} /> },
          { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en el albarán y en su factura" /> },
        ]} />
      {recuperando && para && (
        <RecuperarLineas documentos={para.documentos} albaranes={para.albaranes} puestas={form.lineas} divisa={form.divisa} onCerrar={() => setRecuperando(false)} onRecuperar={(nuevas) => { setLineas((antes) => conRecuperadas(antes, nuevas)); setRecuperando(false); }} />
      )}
      {riesgo.dialogo}
    </ContextoMoneda.Provider>
  );
}
