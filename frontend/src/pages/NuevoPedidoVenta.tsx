import { useEffect, useMemo, useRef, useState, type SetStateAction } from "react";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { CamposNotas, useMaestrosVenta } from "../components/CabeceraVenta";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { CamposEnvioPedido, CamposPedido, usePersonas } from "../components/DatosPedido";
import { useDireccionesEnvio } from "../components/DireccionEnvio";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasVenta } from "../components/LineasVenta";
import { useCargosDocumento } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { ivaDeLinea, lineasPorCalcular, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import {
  conPropuestaDePedido, copiaDeLineas, cuerpoPedidoNuevo, faltaEnPedido, formularioPedidoVacio, propuestaDePedido, SIN_PROPUESTA_PEDIDO, situacionDe, type FormularioPedido, type ParaPedido, type PedidoVenta,
} from "../lib/pedidosVenta";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Cliente } from "../lib/tipos";

/** Cuántos de sus pedidos en curso se enumeran. */
const A_LA_VISTA = 5;

interface Props {
  /** Con qué se abre: ?cliente= o ?copia= con el pedido que se repite. */
  consulta: URLSearchParams;
  onHecho: (pedido: PedidoVenta) => void;
  onCerrar: () => void;
}

/** Un pedido nuevo: con el cliente llega lo habitual en él y se añade lo que pide. Se puede dejar en borrador o confirmarlo ya. */
export function NuevoPedidoVenta({ consulta, onHecho, onCerrar }: Props) {
  const riesgo = useControlRiesgo();
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [para, setPara] = useState<ParaPedido | null>(null);
  const [form, setForm] = useState<FormularioPedido>(formularioPedidoVacio);
  const [copiado, setCopiado] = useState<PedidoVenta | null>(null);
  const [error, setError] = useState("");
  const maestros = useMaestrosVenta(true);
  const { impuestos } = useImpuestos(true);
  const tiposIva = useTiposIvaEmpresa(true);
  const ivaRegimen = useMemo(() => ivaDelRegimen(cliente?.regimenIva, tiposIva), [cliente, tiposIva]);
  const direcciones = useDireccionesEnvio(cliente?.sujetoId);
  const personas = usePersonas(cliente?.sujetoId);

  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  const cargos = useCargosDocumento({ clienteId: cliente?.id ?? "", lineas: lineasPorCalcular(form.lineas, suIva), fecha: form.fecha });

  const poner = (cambio: Partial<FormularioPedido>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));

  /** Con el cliente llegan lo habitual en él y lo que ya tiene pedido. */
  async function empezar(c: Cliente) {
    setError("");
    if (c.esPotencial) return setError(`${c.nombre} es un cliente potencial: solo se le hacen presupuestos.`);
    try {
      setPara(await api.get<ParaPedido>(`/pedidos-venta/nuevo?clienteId=${c.id}`));
      setCliente(c);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido empezar el pedido.");
    }
  }
  useEffect(() => {
    const [suCliente, copia] = [consulta.get("cliente"), consulta.get("copia")];
    if (!suCliente && !copia) return;
    const original = copia ? api.get<PedidoVenta>(`/pedidos-venta/${copia}`) : Promise.resolve(null);
    original.then(async (p) => {
      await empezar(await api.get<Cliente>(`/clientes/${p?.clienteId ?? suCliente}`));
      if (!p) return;
      setCopiado(p);
      poner({ solicitadoPor: p.solicitadoPor ?? "", via: p.via ?? "", almacenId: p.almacenId ?? "", centroCosteId: p.centroCosteId ?? "", formaPagoId: p.formaPagoId ?? "", lineas: copiaDeLineas(p) });
    }).catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Los artículos se quedan, con los precios del otro cliente. */
  function otroCliente() {
    setCliente(null);
    setPara(null);
    setLineas((antes) => antes.map((l) => (l.aMano ? l : { ...l, tarifa: undefined })));
  }

  const propuesta = useMemo(() => (para ? propuestaDePedido(para, direcciones?.[0] ?? "") : SIN_PROPUESTA_PEDIDO), [para, direcciones]);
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
    await riesgo.ejecutar((cabeceras) => api.post<PedidoVenta>("/pedidos-venta", { ...cuerpoPedidoNuevo(cliente.id, form, suIva), ...cargos.cuerpo(), confirmar }, cabeceras), onHecho);
  }

  const abiertos = para?.abiertos ?? [];
  const repetido = form.referencia.trim() ? abiertos.find((p) => p.referencia?.trim().toLowerCase() === form.referencia.trim().toLowerCase()) : undefined;
  return (
    <>
      <Ficha titulo="Nuevo pedido" sigueAbierta textoGuardar="Dejar en borrador" onCerrar={onCerrar} onGuardar={() => guardar(false)} principal={{ texto: "Confirmar pedido", onHacer: () => guardar(true) }}
        subtitulo={cliente && <span>{cliente.nombre}</span>}
        pestanas={[
          {
            id: "pedido", titulo: "Pedido",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {cliente ? (
                  <p className="elegido-documento">
                    <span>Cliente</span> <strong><Enlace a={`/clientes/${cliente.id}`}>{cliente.nombre}</Enlace></strong> <span className="mono">{cliente.codigo}</span>
                    <button type="button" className="btn small ghost" onClick={otroCliente}>Cambiar</button>
                  </p>
                ) : (
                  <div className="rejilla"><Campo etiqueta="Cliente" id="pv_cliente" ancho={4}><BuscadorCliente id="pv_cliente" autoFocus onElegir={(c) => void empezar(c)} /></Campo></div>
                )}
                {cliente && (
                  <>
                    {abiertos.length > 0 && <Abiertos pedidos={abiertos} />}
                    <CamposPedido form={form} poner={poner} maestros={maestros} formaPagoCliente={para?.propuesta.formaPago?.nombre} personas={personas} />
                    {repetido && <p className="aviso error" role="alert">Su número {repetido.referencia} ya está en el pedido <Enlace a={`/pedidos-venta/${repetido.id}`} className="mono">{repetido.numeroCompleto}</Enlace>: comprueba que no esté repetido.</p>}
                    <h3 className="seccion-ficha">Lo que se pide</h3>
                    {copiado && <p className="aviso" role="note">Es lo mismo que el {copiado.numeroCompleto}, con los precios de hoy.</p>}
                    <LineasVenta documento="pedido" lineas={form.lineas} onCambio={setLineas} clienteId={cliente.id} fecha={form.fecha} almacenId={form.almacenId} impuestos={impuestos} ivaRegimen={ivaRegimen}
                      conRecargo={!!cliente.recargoEquivalencia} cargos={cargos} />
                  </>
                )}
              </>
            ),
          },
          { id: "envio", titulo: "Envío", contenido: <CamposEnvioPedido form={form} poner={poner} maestros={maestros} direcciones={direcciones ?? []} /> },
          { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en el pedido, en su albarán y en su factura" /> },
        ]} />
      {riesgo.dialogo}
    </>
  );
}

/** Lo que el cliente ya tiene pedido y no se le ha entregado, para no apuntarlo dos veces. */
function Abiertos({ pedidos }: { pedidos: ParaPedido["abiertos"] }) {
  return (
    <div className="aviso aviso-lista" role="note">
      {pedidos.length === 1 ? "Ya tiene un pedido por entregar:" : `Ya tiene ${pedidos.length} pedidos por entregar:`}
      <ul>
        {pedidos.slice(0, A_LA_VISTA).map((p) => (
          <li key={p.id}>
            <Enlace a={`/pedidos-venta/${p.id}`} className="mono">{p.numeroCompleto}</Enlace>{p.referencia && ` (${p.referencia})`} del {fecha(p.fecha)}{p.fechaEntrega && `, para el ${fecha(p.fechaEntrega)}`}: {eur(p.base)}, {situacionDe(p).nombre.toLowerCase()}
          </li>
        ))}
        {pedidos.length > A_LA_VISTA && <li>y {pedidos.length - A_LA_VISTA} más</li>}
      </ul>
    </div>
  );
}
