import { useEffect, useMemo, useRef, useState, type SetStateAction } from "react";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { CamposEnvio, CamposNotas, useMaestrosVenta } from "../components/CabeceraVenta";
import { ClienteDocumento } from "../components/ClienteDocumento";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { CamposPedido, usePersonas } from "../components/DatosPedido";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { EnCurso } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { RecuperarLineas } from "../components/RecuperarLineas";
import { useCampoSerie } from "../components/SelectorSerie";
import { useCargosDocumento } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { conRecuperadas, ivaDeLinea, lineaRecuperada, lineasPorCalcular, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { ContextoMoneda, useCambioDeDivisa, useMonedaDeVenta, useMonedaQueToca } from "../lib/moneda";
import {
  conCargosDePresupuestos, conPropuestaDePedido, copiaDeLineas, cuerpoPedidoNuevo, faltaEnPedido, formularioPedidoVacio, propuestaDePedido, SIN_PROPUESTA_PEDIDO, situacionDe, useCargosDePresupuestos,
  type FormularioPedido, type ParaPedido, type PedidoVenta,
} from "../lib/pedidosVenta";
import { aQuienSeFactura, avisoOtrosPagadores, useCambioDePagador, usePagador } from "../lib/pagadorVenta";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Cliente } from "../lib/tipos";

interface Props {
  /** Con qué se abre: ?cliente=, ?presupuesto= con el que se pide o ?copia= con el pedido que se repite. */
  consulta: URLSearchParams;
  onHecho: (pedido: PedidoVenta) => void;
  onCerrar: () => void;
}

/** Un pedido nuevo: con el cliente llega lo habitual en él y se añade lo que pide, de sus presupuestos o del catálogo. Se puede dejar en borrador o confirmarlo ya. */
export function NuevoPedidoVenta({ consulta, onHecho, onCerrar }: Props) {
  const riesgo = useControlRiesgo();
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [para, setPara] = useState<ParaPedido | null>(null);
  const [form, setForm] = useState<FormularioPedido>(formularioPedidoVacio);
  const [copiado, setCopiado] = useState<PedidoVenta | null>(null);
  const [error, setError] = useState("");
  const [recuperando, setRecuperando] = useState(false);
  const maestros = useMaestrosVenta(true);
  const { impuestos } = useImpuestos(true);
  const tiposIva = useTiposIvaEmpresa(true);
  const pagador = usePagador(form.facturarAId, cliente, tiposIva, para && { otro: para.propuesta.facturarA, formaPago: para.propuesta.formaPago?.nombre });
  const { ivaRegimen } = pagador;
  const direcciones = useDireccionesEnvio(cliente?.sujetoId);
  const personas = usePersonas(cliente?.sujetoId);
  const numeracion = useCampoSerie("pv_serie", "PedidoVenta", { terceroId: cliente?.id, centroId: form.centroCosteId });

  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  const moneda = useMonedaDeVenta(form, form.fecha);
  const cargos = useCargosDocumento({ clienteId: cliente?.id ?? "", facturarAId: aQuienSeFactura(form.facturarAId), lineas: lineasPorCalcular(form.lineas, suIva), fecha: form.fecha, moneda });

  const poner = (cambio: Partial<FormularioPedido>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));

  const cambiarPagador = useCambioDePagador({ form, poner, setLineas, cargos, cliente, actual: pagador, tiposIva, impuestos });
  const cambiarDivisa = useCambioDeDivisa({ form, poner, setLineas, cargos, moneda, fecha: form.fecha });

  const documentos = useMemo(() => para?.documentos ?? [], [para]);
  useCargosDePresupuestos(cargos, form.lineas, documentos);
  useMonedaQueToca({ form, documentos, delPagador: consulta.get("copia") ? null : pagador.divisa, poner, cambiarDivisa });

  /** Con el cliente llegan lo habitual en él, lo que ya tiene pedido y lo que se le ha presupuestado. */
  async function empezar(c: Cliente, presupuesto?: string) {
    setError("");
    if (c.esPotencial) return setError(`${c.nombre} es un cliente potencial: solo se le hacen presupuestos.`);
    try {
      const suyo = await api.get<ParaPedido>(`/pedidos-venta/nuevo?clienteId=${c.id}`);
      const d = presupuesto ? suyo.documentos?.find((x) => x.id === presupuesto) : undefined;
      if (presupuesto && !d) setError("A ese presupuesto no le queda nada por pedir.");
      setPara(suyo);
      setCliente(c);
      if (d) setLineas((antes) => conRecuperadas(antes, d.lineas.map((l) => lineaRecuperada(d, l))));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido empezar el pedido.");
    }
  }
  useEffect(() => {
    const [suCliente, copia, presupuesto] = ["cliente", "copia", "presupuesto"].map((k) => consulta.get(k));
    if (presupuesto) {
      api.get<{ clienteId: string }>(`/presupuestos/${presupuesto}`).then((p) => api.get<Cliente>(`/clientes/${p.clienteId}`)).then((c) => empezar(c, presupuesto)).catch((e: Error) => setError(e.message));
      return;
    }
    if (!suCliente && !copia) return;
    const original = copia ? api.get<PedidoVenta>(`/pedidos-venta/${copia}`) : Promise.resolve(null);
    original.then(async (p) => {
      await empezar(await api.get<Cliente>(`/clientes/${p?.clienteId ?? suCliente}`));
      if (!p) return;
      setCopiado(p);
      cargos.empezar(p.clienteId, p.cargos);
      poner({ solicitadoPor: p.solicitadoPor ?? "", via: p.via ?? "", almacenId: p.almacenId ?? "", centroCosteId: p.centroCosteId ?? "", formaPagoId: p.formaPagoId ?? "", facturarAId: p.facturarAId ?? "", divisa: p.divisa ?? "EUR", lineas: copiaDeLineas(p) });
    }).catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Lo que salía de sus presupuestos se quita, con sus cargos; los artículos sueltos se quedan, con los precios del otro cliente. */
  function otroCliente() {
    cargos.cambiar((lista) => conCargosDePresupuestos(lista, [], documentos.filter((d) => form.lineas.some((l) => l.origen?.id === d.id))));
    setCliente(null);
    setPara(null);
    setLineas((antes) => antes.filter((l) => !l.origen).map((l) => (l.aMano ? l : { ...l, tarifa: undefined })));
  }

  // La cabecera propuesta cambia con los presupuestos que se recuperan: se pone donde no se haya escrito otra cosa.
  const deSusDocumentos = [...new Set(form.lineas.map((l) => l.origen?.id ?? ""))].join();
  const propuesta = useMemo(() => (para ? propuestaDePedido(para, form.lineas, direcciones?.[0] ?? "") : SIN_PROPUESTA_PEDIDO), [para, deSusDocumentos, direcciones]); // eslint-disable-line react-hooks/exhaustive-deps
  const anterior = useRef(SIN_PROPUESTA_PEDIDO);
  useEffect(() => {
    const antes = anterior.current;
    anterior.current = propuesta;
    setForm((f) => conPropuestaDePedido(f, antes, propuesta));
  }, [propuesta]);

  async function guardar(confirmar: boolean) {
    if (!cliente) throw new ErrorFicha("Elige de quién es el pedido.", "pedido");
    const falta = faltaEnPedido(form.lineas);
    if (falta) throw new ErrorFicha(falta, "pedido");
    await riesgo.ejecutar((cabeceras) => api.post<PedidoVenta>("/pedidos-venta", { ...cuerpoPedidoNuevo(cliente.id, form, suIva), ...cargos.cuerpo(), serie: numeracion.serie, confirmar }, cabeceras), onHecho);
  }

  const abiertos = para?.abiertos ?? [];
  const otrosPagadores = avisoOtrosPagadores(form.lineas, documentos, form.facturarAId);
  const repetido = form.referencia.trim() ? abiertos.find((p) => p.referencia?.trim().toLowerCase() === form.referencia.trim().toLowerCase()) : undefined;
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo="Nuevo pedido" sigueAbierta textoGuardar="Dejar en borrador" onCerrar={onCerrar} onGuardar={() => guardar(false)} principal={{ texto: "Confirmar pedido", onHacer: () => guardar(true) }}
        subtitulo={cliente && <span>{cliente.nombre}</span>}
        pestanas={[
          {
            id: "pedido", titulo: "Pedido",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {cliente ? <ClienteDocumento cliente={cliente} onOtroCliente={otroCliente} pagador={pagador} onPagador={cambiarPagador} /> : (
                  <div className="rejilla"><Campo etiqueta="Cliente" id="pv_cliente" ancho={4}><BuscadorCliente id="pv_cliente" autoFocus onElegir={(c) => void empezar(c)} /></Campo></div>
                )}
                {cliente && (
                  <>
                    <EnCurso uno="Ya tiene un pedido por entregar" varios="pedidos por entregar" ruta="/pedidos-venta" documentos={abiertos}
                      detalle={(p) => `${p.fechaEntrega ? `, para el ${fecha(p.fechaEntrega)}` : ""}: ${eur(p.base)}, ${situacionDe(p).nombre.toLowerCase()}`} />
                    <CamposPedido form={form} poner={poner} maestros={maestros} formaPagoCliente={pagador.formaPago} personas={personas} serie={numeracion.campo} divisa={{ moneda, cambiar: cambiarDivisa, fija: form.lineas.some((l) => l.origen) }} />
                    {repetido && <p className="aviso error" role="alert">Su número {repetido.referencia} ya está en el pedido <Enlace a={`/pedidos-venta/${repetido.id}`} className="mono">{repetido.numeroCompleto}</Enlace>: comprueba que no esté repetido.</p>}
                    <h3 className="seccion-ficha">Lo que se pide</h3>
                    {otrosPagadores && <p className="aviso" role="note">{otrosPagadores}</p>}
                    {copiado && <p className="aviso" role="note">Es lo mismo que el {copiado.numeroCompleto}, con los precios de hoy.</p>}
                    <LineasVenta documento="pedido" lineas={form.lineas} onCambio={setLineas} clienteId={cliente.id} facturarAId={aQuienSeFactura(form.facturarAId)} fecha={form.fecha} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen}
                      conRecargo={pagador.conRecargo} cargos={cargos} onRecuperar={documentos.length > 0 ? () => setRecuperando(true) : undefined} textoRecuperar={`Recuperar de sus presupuestos (${documentos.length})`} />
                  </>
                )}
              </>
            ),
          },
          { id: "envio", titulo: "Envío", contenido: <CamposEnvio form={form} poner={poner} maestros={maestros} direcciones={direcciones ?? []} /> },
          { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en el pedido, en su albarán y en su factura" /> },
        ]} />
      {recuperando && (
        <RecuperarLineas para="pedido" documentos={documentos} puestas={form.lineas} divisa={form.divisa} onCerrar={() => setRecuperando(false)} onRecuperar={(nuevas) => { setLineas((antes) => conRecuperadas(antes, nuevas)); setRecuperando(false); }} />
      )}
      {riesgo.dialogo}
    </ContextoMoneda.Provider>
  );
}
