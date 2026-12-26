import { useEffect, useMemo, useRef, useState, type SetStateAction } from "react";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { CamposEntregaCompra, CamposPedidoCompra, ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposNotas } from "../components/CabeceraVenta";
import { usePersonas } from "../components/DatosPedido";
import { EnCurso } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasCompra } from "../components/LineasCompra";
import { useCampoSerie } from "../components/SelectorSerie";
import type { Articulo } from "../lib/articulos";
import { conPropuesta, NINGUNO } from "../lib/cabeceraVenta";
import type { CargoEscrito } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { useConceptosCompra, useConceptosDeArticulos, useConceptosDeSiempre } from "../lib/conceptosCompra";
import { eur, fecha } from "../lib/format";
import { hoyIso, masDias } from "../lib/hoy";
import { useImpuestos } from "../lib/impuestos";
import { ContextoMoneda, useMonedaDeVenta } from "../lib/moneda";
import {
  cabeceraDelProveedor, conArticulo, copiaDeCompra, cuerpoCompraNueva, faltaEnCompra, formularioCompraVacio, lineasPorCalcular, lineaVacia, situacionDeCompra, type FormularioPedidoCompra, type LineaForm, type ParaPedidoCompra, type Pedido,
} from "../lib/pedidosCompra";
import { useEmpresaEnRecargo, useTiposIvaEmpresa } from "../lib/regimenIva";
import { pedidoDeSolicitud, type SolicitudCompra } from "../lib/solicitudesCompra";
import type { Proveedor } from "../lib/tipos";

interface Props {
  /** Con qué se abre: ?proveedor=, ?articulo=, ?copia= con el pedido que se repite o ?solicitud= con la solicitud aprobada que se pide. */
  consulta: URLSearchParams;
  onHecho: (pedido: Pedido) => void;
  onCerrar: () => void;
}

const SIN_PROPUESTA: Partial<FormularioPedidoCompra> = cabeceraDelProveedor({
  propuesta: { incoterm: null, portes: "NoAplica", transportista: null, formaPago: null, observaciones: null, divisa: null, plazoEntregaDias: null, fechaPrevista: null, pedidoMinimo: null, idioma: null, comprador: null }, abiertos: [], aviso: null,
});

/** Un pedido de compra nuevo: con el proveedor llega lo habitual en él y se añade lo que se le pide. Se puede dejar en borrador o confirmarlo ya. */
export function NuevoPedidoCompra({ consulta, onHecho, onCerrar }: Props) {
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  /** Quien vende sin tener ficha: solo su nombre. */
  const [sinFicha, setSinFicha] = useState<string | null>(null);
  const [para, setPara] = useState<ParaPedidoCompra | null>(null);
  const [form, setForm] = useState<FormularioPedidoCompra>(formularioCompraVacio);
  const [copiado, setCopiado] = useState<Pedido | null>(null);
  const [solicitud, setSolicitud] = useState<SolicitudCompra | null>(null);
  const [error, setError] = useState("");
  const maestros = useMaestrosCompra(true);
  const { impuestos } = useImpuestos(true);
  const tipos = useTiposIvaEmpresa(true);
  const conRecargo = useEmpresaEnRecargo(true);
  const personas = usePersonas(proveedor?.sujetoId);
  const numeracion = useCampoSerie("pc_serie", "PedidoCompra", { terceroId: proveedor?.id, centroId: form.centroCosteId });

  const moneda = useMonedaDeVenta(form, form.fecha);
  const poner = (cambio: Partial<FormularioPedidoCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaForm[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const [setConceptos] = useState(() => (cambio: (antes: CargoEscrito[]) => CargoEscrito[]) => setForm((f) => ({ ...f, conceptos: cambio(f.conceptos) })));
  const conceptos = useConceptosCompra({ lista: form.conceptos, cambiar: setConceptos, proveedorId: proveedor?.id, lineas: lineasPorCalcular(form.lineas), fecha: form.fecha, moneda });
  const quien = proveedor?.id ?? (sinFicha === null ? "" : NINGUNO);
  const conceptosSabidos = useConceptosDeSiempre(quien, moneda, setConceptos);
  const conLosDeArticulos = useConceptosDeArticulos({ quien, lineas: form.lineas, moneda, cambiar: setConceptos });
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos, poner, moneda, fecha: form.fecha });

  /** Con el proveedor llegan lo habitual en él y lo que ya se le ha pedido. */
  async function empezar(p: Proveedor, divisa?: string) {
    setError("");
    try {
      const suyo = await api.get<ParaPedidoCompra>(`/compras/pedidos/nuevo?proveedorId=${p.id}`);
      setPara(suyo);
      setProveedor(p);
      setSinFicha(null);
      const suya = divisa ?? suyo.propuesta.divisa ?? "EUR";
      if (suya !== form.divisa) await cambiarDivisa(suya);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido abrir el pedido.");
    }
  }
  useEffect(() => {
    const [suProveedor, copia, suSolicitud, articulo] = ["proveedor", "copia", "solicitud", "articulo"].map((k) => consulta.get(k));
    async function abrir() {
      if (suSolicitud) {
        const s = await api.get<SolicitudCompra>(`/compras/solicitudes/${suSolicitud}`);
        const { cabecera, lineas, proveedorId, proveedorTexto } = pedidoDeSolicitud(s, hoyIso());
        setSolicitud(s);
        poner(cabecera);
        setLineas(lineas);
        if (proveedorId) await empezar(await api.get<Proveedor>(`/proveedores/${proveedorId}`));
        else if (proveedorTexto) setSinFicha(proveedorTexto);
      }
      if (copia) {
        const p = await api.get<Pedido>(`/compras/pedidos/${copia}`);
        setCopiado(p);
        poner({
          almacenId: p.almacenId ?? "", direccionEntrega: p.direccionEntrega ?? "", atencionDe: p.atencionDe ?? "", formaPagoId: p.formaPagoId ?? "", centroCosteId: p.centroCosteId ?? "", divisa: p.divisa ?? "EUR", ...copiaDeCompra(p),
          ...(!p.proveedorId && { incoterm: p.incoterm ?? "", portes: p.portes ?? "NoAplica", transportistaId: p.transportistaId ?? "", observaciones: p.observaciones ?? "" }),
        });
        if (p.proveedorId) await empezar(await api.get<Proveedor>(`/proveedores/${p.proveedorId}`), p.divisa ?? "EUR");
        else setSinFicha(p.proveedorTexto ?? "");
      }
      if (articulo) setLineas([conArticulo(lineaVacia(), await api.get<Articulo>(`/productos/${articulo}`))]);
      if (suProveedor) await empezar(await api.get<Proveedor>(`/proveedores/${suProveedor}`));
    }
    void abrir().catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Las líneas se quedan, con los precios del otro. */
  function otroProveedor() {
    setProveedor(null);
    setSinFicha(null);
    setPara(null);
  }

  // Lo habitual en el proveedor se pone donde no se haya escrito otra cosa.
  const propuesta = useMemo(() => (para ? cabeceraDelProveedor(para) : SIN_PROPUESTA), [para]);
  const anterior = useRef(SIN_PROPUESTA);
  useEffect(() => {
    const antes = anterior.current;
    anterior.current = propuesta;
    setForm((f) => conPropuesta(f, antes, propuesta));
  }, [propuesta]);

  // Llega cuando llegue el artículo que más tarda; sin saberlo, con el plazo del proveedor.
  const plazo = Math.max(0, ...form.lineas.map((l) => l.propuesta?.plazoEntregaDias ?? 0)) || (para?.propuesta.plazoEntregaDias ?? 0);
  const entregaPropuesta = plazo > 0 && form.fecha ? masDias(form.fecha, plazo) : "";

  async function guardar(confirmar: boolean) {
    if (!proveedor && !sinFicha?.trim()) throw new ErrorFicha("Selecciona el proveedor.", "pedido");
    const falta = faltaEnCompra(form.lineas);
    if (falta) throw new ErrorFicha(falta, "pedido");
    const cuerpo = cuerpoCompraNueva(form);
    onHecho(await api.post<Pedido>("/compras/pedidos", {
      ...cuerpo, conceptos: conceptosSabidos || cuerpo.conceptos.some((c) => !c.porDefecto) ? conLosDeArticulos(cuerpo.conceptos) : null, fechaPrevista: form.fechaPrevista || entregaPropuesta || null, proveedorId: proveedor?.id ?? null, proveedorTexto: proveedor?.nombre ?? sinFicha?.trim(),
      serie: numeracion.serie, confirmar,
    }));
  }

  const abiertos = para?.abiertos ?? [];
  const suya = form.referencia.trim().toLowerCase();
  const repetido = suya ? abiertos.find((p) => p.referencia?.trim().toLowerCase() === suya) : undefined;
  const minimo = para?.propuesta.pedidoMinimo && (para.propuesta.divisa ?? "EUR") === form.divisa ? para.propuesta.pedidoMinimo : null;
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo="Nuevo pedido de compra" sigueAbierta textoGuardar="Guardar en borrador" onCerrar={onCerrar} onGuardar={() => guardar(false)} principal={{ texto: "Confirmar pedido", onHacer: () => guardar(true) }}
        subtitulo={(proveedor || sinFicha) && <span>{proveedor?.nombre ?? sinFicha}</span>}
        pestanas={[
          {
            id: "pedido", titulo: "Pedido",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {solicitud && <p className="aviso" role="note"><span>Solicitud de compra <Enlace a={`/solicitudes-compra/${solicitud.id}`}>{solicitud.numero}</Enlace> · {solicitud.solicitante}</span></p>}
                {proveedor ? <ProveedorDocumento proveedor={proveedor} onOtro={otroProveedor} /> : sinFicha !== null ? (
                  <div className="rejilla">
                    <Campo etiqueta="Nombre del proveedor" id="pc_provtxt" ancho={4}><input id="pc_provtxt" maxLength={200} autoFocus={!copiado} value={sinFicha} onChange={(e) => setSinFicha(e.target.value)} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={otroProveedor}>Buscar proveedor</button></div>
                  </div>
                ) : (
                  <div className="rejilla">
                    <Campo etiqueta="Proveedor" id="pc_prov" ancho={4}><BuscadorProveedor id="pc_prov" autoFocus onElegir={(p) => void empezar(p)} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => setSinFicha("")}>Proveedor sin ficha</button></div>
                  </div>
                )}
                {para?.aviso && <p className="aviso error" role="alert">{para.aviso}</p>}
                {(proveedor || sinFicha !== null || form.lineas.length > 0) && (
                  <>
                    <EnCurso uno="Existe un pedido pendiente de recibir" varios="pedidos por recibir" ruta="/pedidos-compra" documentos={abiertos}
                      detalle={(p) => `${p.fechaPrevista ? `, para el ${fecha(p.fechaPrevista)}` : ""}: ${eur(p.base)}, ${situacionDeCompra(p).nombre.toLowerCase()}`} />
                    <CamposPedidoCompra form={form} poner={poner} maestros={maestros} entregaPropuesta={entregaPropuesta} formaPagoProveedor={para?.propuesta.formaPago?.nombre} personas={personas} serie={numeracion.campo} divisa={{ moneda, cambiar: cambiarDivisa }} />
                    {repetido && <p className="aviso error" role="alert"><span>La referencia {repetido.referencia} figura en el pedido <Enlace a={`/pedidos-compra/${repetido.id}`} className="mono">{repetido.numeroCompleto}</Enlace>: posible duplicado.</span></p>}
                    <h3 className="seccion-ficha">Líneas</h3>
                    {copiado && <p className="aviso" role="note">Copia del {copiado.numeroCompleto}, con precios actuales.</p>}
                    <LineasCompra lineas={form.lineas} onCambio={setLineas} proveedorId={proveedor?.id ?? ""} fecha={form.fecha} almacenes={maestros.almacenes} iva={{ proveedor, tipos, impuestos }} conRecargo={conRecargo} minimo={minimo} conceptos={conceptos} />
                  </>
                )}
              </>
            ),
          },
          { id: "entrega", titulo: "Entrega", contenido: <CamposEntregaCompra form={form} poner={poner} maestros={maestros} /> },
          { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en el pedido" /> },
        ]} />
    </ContextoMoneda.Provider>
  );
}
