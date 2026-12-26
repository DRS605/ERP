import { useEffect, useMemo, useRef, useState, type SetStateAction } from "react";
import { AdjuntosPorSubir } from "../components/Adjuntos";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { ProveedorDocumento, useDivisaDeCompra, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposNotas } from "../components/CabeceraVenta";
import { CamposAlbaranCompra, CamposTransporteCompra } from "../components/DatosAlbaranCompra";
import { EnCurso } from "../components/DocumentoLeido";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasAlbaranCompra } from "../components/LineasAlbaranCompra";
import { RecuperarDePedidos } from "../components/RecuperarDePedidos";
import { useCampoSerie } from "../components/SelectorSerie";
import {
  cabeceraQueToca, conRecuperadas, cuerpoAlbaranCompraNuevo, cuerpoLineaAlbaran, formularioAlbaranCompraVacio, lineaDeArticulo, lineaDePedidoPorRecibir, pedidosPuestos, SIN_CABECERA, type AlbaranCompra, type CabeceraPropuesta,
  type FormularioAlbaranCompra, type LineaAlbaranForm, type ParaAlbaranCompra,
} from "../lib/albaranesCompra";
import { almacenDePartida } from "../lib/almacenes";
import type { Articulo } from "../lib/articulos";
import { conPropuesta, NINGUNO } from "../lib/cabeceraVenta";
import type { CargoEscrito } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { useConceptosCompra, useConceptosDeArticulos, useConceptosDeSiempre } from "../lib/conceptosCompra";
import { cuerpoAdjuntoFactura, TIPOS_ADJUNTO_FACTURA } from "../lib/facturasCompra";
import { fecha } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { ContextoMoneda, enPalabras, monedaDeOrigen, useMonedaDeVenta, useMonedaPropuesta } from "../lib/moneda";
import { faltaEnCompra, lineasPorCalcular, useArticulosDeLineas } from "../lib/pedidosCompra";
import { useEmpresaEnRecargo, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  /** Con qué se abre: ?proveedor=, ?pedidos= con uno o varios pedidos separados por comas o ?articulo=. */
  consulta: URLSearchParams;
  onHecho: (albaran: AlbaranCompra) => void;
  onCerrar: () => void;
}

/** Un albarán de compra nuevo: con el proveedor llega lo que tiene por servir en sus pedidos, y se añade lo que haya traído sin pedido. */
export function NuevoAlbaranCompra({ consulta, onHecho, onCerrar }: Props) {
  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  /** Quien vende sin tener ficha: solo su nombre. */
  const [sinFicha, setSinFicha] = useState<string | null>(null);
  const [para, setPara] = useState<ParaAlbaranCompra | null>(null);
  const [form, setForm] = useState<FormularioAlbaranCompra>(formularioAlbaranCompraVacio);
  const [ficheros, setFicheros] = useState<File[]>([]);
  const toast = useToast();
  const [error, setError] = useState("");
  const [recuperando, setRecuperando] = useState(false);
  const [guardarPrecios, setGuardarPrecios] = useState<boolean | null>(null);
  const maestros = useMaestrosCompra(true);
  const { impuestos } = useImpuestos(true);
  const tipos = useTiposIvaEmpresa(true);
  const conRecargo = useEmpresaEnRecargo(true);
  const numeracion = useCampoSerie("ac_serie", "AlbaranCompra", { terceroId: proveedor?.id, centroId: form.centroCosteId });

  const moneda = useMonedaDeVenta(form, form.fecha);
  const poner = (cambio: Partial<FormularioAlbaranCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaAlbaranForm[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));
  const [setConceptos] = useState(() => (cambio: (antes: CargoEscrito[]) => CargoEscrito[]) => setForm((f) => ({ ...f, conceptos: cambio(f.conceptos) })));
  const articuloDe = useArticulosDeLineas(form.lineas);
  const suyos = pedidosPuestos(para, form.lineas);
  const conceptos = useConceptosCompra({
    de: "albaran", lista: form.conceptos, cambiar: setConceptos, proveedorId: proveedor?.id, lineas: lineasPorCalcular(form.lineas, cuerpoLineaAlbaran), fecha: form.fecha, moneda, siempre: suyos.length > 0,
  });
  // Lo de un pedido ya trae los conceptos que se acordaron en él: los que la empresa añade siempre son de lo que llega sin pedido.
  const quien = proveedor?.id ?? (sinFicha === null ? "" : NINGUNO);
  const conceptosSabidos = useConceptosDeSiempre(suyos.length > 0 ? "" : quien, moneda, setConceptos) || suyos.length > 0;
  const conLosDeArticulos = useConceptosDeArticulos({ quien, lineas: form.lineas, moneda, cambiar: setConceptos });
  const cambiarDivisa = useDivisaDeCompra({ lineas: form.lineas, setLineas, conceptos, poner, moneda, fecha: form.fecha });
  useMonedaPropuesta(monedaDeOrigen(suyos) ?? (para && { divisa: para.propuesta.divisa ?? "EUR", cambio: "", obligada: false }), { form, poner, cambiarDivisa });

  /** Con el proveedor llegan lo habitual en él y lo que tiene por servir. @param pedidos Los que se reciben. */
  async function empezar(p: Proveedor, pedidos: string[] = []) {
    setError("");
    try {
      const suyo = await api.get<ParaAlbaranCompra>(`/compras/albaranes/nuevo?proveedorId=${p.id}`);
      const elegidos = suyo.pedidos.filter((x) => pedidos.includes(x.id));
      const enSuMoneda = elegidos.filter((x) => (x.divisa ?? "EUR") === (elegidos[0].divisa ?? "EUR"));
      if (pedidos.length > elegidos.length) setError(pedidos.length === 1 ? "El pedido no tiene cantidades pendientes de recibir." : "Alguno de los pedidos seleccionados no tiene cantidades pendientes de recibir o es de otro proveedor.");
      else if (enSuMoneda.length < elegidos.length) setError(`Los pedidos en ${[...new Set(elegidos.map((x) => enPalabras(x.divisa)))].join(" y en ")} no se pueden combinar. Se han añadido los pedidos en ${enPalabras(elegidos[0].divisa)}.`);
      setProveedor(p);
      setSinFicha(null);
      setPara(suyo);
      setLineas((antes) => conRecuperadas(antes, enSuMoneda.flatMap((x) => x.lineas.map((l) => lineaDePedidoPorRecibir(x, l)))));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido abrir el albarán.");
    }
  }
  useEffect(() => {
    const [suProveedor, articulo] = ["proveedor", "articulo"].map((k) => consulta.get(k));
    const pedidos = (consulta.get("pedidos") ?? "").split(",").filter(Boolean);
    async function abrir() {
      if (articulo) setLineas([lineaDeArticulo(await api.get<Articulo>(`/productos/${articulo}`))]);
      const deQuien = suProveedor ?? (pedidos.length > 0 ? (await api.get<{ proveedorId: string | null }>(`/compras/pedidos/${pedidos[0]}`)).proveedorId : null);
      if (deQuien) await empezar(await api.get<Proveedor>(`/proveedores/${deQuien}`), pedidos);
      else if (pedidos.length > 0) setError("El proveedor del pedido no tiene ficha: la recepción se registra desde el propio pedido.");
    }
    void abrir().catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  /** Lo que salía de sus pedidos se quita; lo demás se queda, con los precios del otro. */
  function otroProveedor() {
    setProveedor(null);
    setSinFicha(null);
    setPara(null);
    setLineas((antes) => antes.filter((l) => !l.dePedido));
  }

  // La cabecera de sus pedidos, o la habitual del proveedor, se pone donde no se haya escrito otra cosa.
  const clave = suyos.map((p) => p.id).join();
  const propuesta = useMemo<CabeceraPropuesta>(
    () => (para ? cabeceraQueToca(para, form.lineas, maestros.almacenes) : { ...SIN_CABECERA, almacenId: almacenDePartida(maestros.almacenes) }),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [para, clave, maestros.almacenes]);
  const anterior = useRef<CabeceraPropuesta>(SIN_CABECERA);
  useEffect(() => {
    const antes = anterior.current;
    anterior.current = propuesta;
    setForm((f) => conPropuesta(f, antes, propuesta));
  }, [propuesta]);

  async function guardar() {
    if (!proveedor && !sinFicha?.trim()) throw new ErrorFicha("Selecciona el proveedor.", "albaran");
    const falta = faltaEnCompra(form.lineas, "El albarán");
    if (falta) throw new ErrorFicha(falta, "albaran");
    const cuerpo = cuerpoAlbaranCompraNuevo(form, articuloDe);
    const albaran = await api.post<AlbaranCompra>("/compras/albaranes", {
      ...cuerpo, conceptos: conceptosSabidos || cuerpo.conceptos.some((c) => !c.porDefecto) ? conLosDeArticulos(cuerpo.conceptos) : null, proveedorId: proveedor?.id ?? null, proveedorTexto: proveedor?.nombre ?? sinFicha?.trim(), serie: numeracion.serie,
      actualizarPrecios: guardarPrecios,
    });
    // El albarán ya está registrado: si un documento no se puede subir, se añade después desde su ficha.
    for (const f of ficheros) {
      await cuerpoAdjuntoFactura(f).then((c) => api.post(`/compras/albaranes/${albaran.id}/adjuntos`, c)).catch((e: Error) => toast(`${f.name}: ${e.message}`, "err"));
    }
    onHecho(albaran);
  }

  const pendientes = para?.pedidos ?? [];
  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo="Nuevo albarán de compra" sigueAbierta textoGuardar="Registrar albarán" onCerrar={onCerrar} onGuardar={guardar} subtitulo={(proveedor || sinFicha) && <span>{proveedor?.nombre ?? sinFicha}</span>}
        pestanas={[
          {
            id: "albaran", titulo: "Albarán",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                {proveedor ? <ProveedorDocumento proveedor={proveedor} onOtro={otroProveedor} /> : sinFicha !== null ? (
                  <div className="rejilla">
                    <Campo etiqueta="Nombre del proveedor" id="ac_provtxt" ancho={4}><input id="ac_provtxt" maxLength={200} autoFocus value={sinFicha} onChange={(e) => setSinFicha(e.target.value)} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={otroProveedor}>Buscar proveedor</button></div>
                  </div>
                ) : (
                  <div className="rejilla">
                    <Campo etiqueta="Proveedor" id="ac_prov" ancho={4}><BuscadorProveedor id="ac_prov" autoFocus onElegir={(p) => void empezar(p)} /></Campo>
                    <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => setSinFicha("")}>Proveedor sin ficha</button></div>
                  </div>
                )}
                {para?.aviso && <p className="aviso error" role="alert">{para.aviso}</p>}
                {(proveedor || sinFicha !== null || form.lineas.length > 0) && (
                  <>
                    {suyos.length === 0 && (
                      <EnCurso uno="Pedido pendiente de recibir" varios="pedidos pendientes de recibir" ruta="/pedidos-compra" documentos={pendientes}
                        detalle={(p) => `${p.fechaPrevista ? `, entrega ${fecha(p.fechaPrevista)}` : ""}: ${p.lineas.length} ${p.lineas.length === 1 ? "línea" : "líneas"}`} />
                    )}
                    <CamposAlbaranCompra form={form} poner={poner} maestros={maestros} formaPagoProveedor={para?.propuesta.formaPago?.nombre} conPedidos={suyos.length > 0} serie={numeracion.campo} divisa={{ moneda, cambiar: cambiarDivisa, fija: suyos.length > 0 }} />
                    <h3 className="seccion-ficha">Líneas</h3>
                    <LineasAlbaranCompra lineas={form.lineas} onCambio={setLineas} articuloDe={articuloDe} proveedorId={proveedor?.id ?? ""} fecha={form.fecha} almacenes={maestros.almacenes} iva={{ proveedor, tipos, impuestos }} conRecargo={conRecargo}
                      conceptos={conceptos} pedidos={pendientes} onRecuperar={pendientes.length > 0 ? () => setRecuperando(true) : undefined} />
                    {proveedor && form.lineas.some((l) => l.productoId) && (
                      <label className="casilla"><input type="checkbox" checked={guardarPrecios ?? para?.actualizarPrecios ?? true} onChange={(e) => setGuardarPrecios(e.target.checked)} /> Actualizar los precios del proveedor</label>
                    )}
                  </>
                )}
              </>
            ),
          },
          { id: "transporte", titulo: "Transporte", contenido: <CamposTransporteCompra form={form} poner={poner} maestros={maestros} proveedor={proveedor} /> },
          { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en el albarán" /> },
          { id: "adjuntos", titulo: "Adjuntos", contenido: <AdjuntosPorSubir ficheros={ficheros} tipos={TIPOS_ADJUNTO_FACTURA} textoAnadir="Adjuntar documento" onCambio={setFicheros} /> },
        ]} />
      {recuperando && (
        <RecuperarDePedidos pedidos={pendientes} puestas={form.lineas} divisa={suyos.length > 0 ? form.divisa : undefined} onCerrar={() => setRecuperando(false)}
          onRecuperar={(nuevas) => { setLineas((antes) => conRecuperadas(antes, nuevas)); setRecuperando(false); }} />
      )}
    </ContextoMoneda.Provider>
  );
}
