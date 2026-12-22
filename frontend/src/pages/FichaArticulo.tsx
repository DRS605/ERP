import { useEffect, useMemo, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { SeccionRegistro, useBajaTercero } from "../components/BajaTercero";
import { faltaObligatorio, PestanaCamposPersonalizados, useCamposPersonalizados, useObligatoriosEstandar } from "../components/CamposPersonalizados";
import { cantidad, eurPrecio, fecha } from "../lib/format";
import { numeroDeTexto } from "../lib/tabla";
import {
  cambiaComposicion, cambianNiveles, cambianProveedores, CLASES_ARTICULO, conIva, cuerpoArticulo, cuerpoComposicion, cuerpoNiveles,
  cuerpoProveedores, ErrorArticulo, factorDe, filasComposicion, formularioCopia, formularioDe, formularioVacio, leerImagen, margen, nombreClase, nuevaClave, pestanaArticulo, SEGUIMIENTOS, sinIva,
  type Articulo, type ClaseArticulo, type Composicion, type FamiliaArticulo, type FilaComponente, type FilaProveedor, type FormularioArticulo, type HistoricoPrecio,
  type MovimientoStock, type SeguimientoArticulo,
} from "../lib/articulos";
import type { Opcion } from "../lib/tipos";
import { cantidadCon, useUnidades } from "../lib/unidades";
import { UnidadesArticulo } from "../components/UnidadesArticulo";
import { FiscalArticulo } from "../components/FiscalArticulo";
import { SelectorIva } from "../components/SelectorIva";
import { CuentasContables } from "../components/CuentasContables";
import { useCuentasContables } from "../lib/cuentasContables";
import { impuestosDeVenta, useImpuestos } from "../lib/impuestos";
import { conFamilia, diferenciasConFamilia, precioConMargen } from "../lib/familias";

interface Props {
  /** El artículo a editar; null para darlo de alta. */
  articulo: Articulo | null;
  /** Alta copiando otro artículo: todo menos su código y su código de barras. */
  copiaDe?: Articulo | null;
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra; el artículo como quedó y el mensaje para el usuario. */
  onGuardado: (articulo: Articulo | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (baja, imagen, variante): hay que refrescar la lista. */
  onCambio: () => void;
  /** Abre otro artículo (una variante, su plantilla o un componente); sin él, se enseñan sin enlace. */
  onAbrirArticulo?: (id: string) => void;
  /** Abre un alta copiada de este artículo; sin él, no se ofrece «Duplicar». */
  onDuplicar?: (articulo: Articulo) => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => (Array.isArray(r) ? r : [])).catch(() => [] as T[]);

/**
 * Ficha del artículo: identificación (código único, clase, descripciones, alias, usos e imagen), precios con margen y PVP,
 * fiscal (IVA de venta y de compra, recargo), cuentas contables en la empresa, unidades y logística, almacén (stock, reposición, lote o serie), proveedores, composición, variantes, datos adicionales
 * y notas. Es la misma en la interfaz React y en el marco de la clásica.
 */
export function FichaArticulo({ articulo, copiaDe = null, onCerrar, onGuardado, onCambio, onAbrirArticulo, onDuplicar, pestana }: Props) {
  const [editando, setEditando] = useState<Articulo | null>(articulo);
  const [form, setForm] = useState<FormularioArticulo>(() => (articulo ? formularioDe(articulo) : copiaDe ? formularioCopia(copiaDe) : formularioVacio()));
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [familias, setFamilias] = useState<FamiliaArticulo[]>([]);
  const { impuestos, general } = useImpuestos();
  const [proveedores, setProveedores] = useState<Opcion[]>([]);
  const [historico, setHistorico] = useState<HistoricoPrecio[] | null>(null);
  const [movimientos, setMovimientos] = useState<MovimientoStock[] | null>(null);
  const [composicion, setComposicion] = useState<Composicion | null>(null);
  const [composicionLeida, setComposicionLeida] = useState(false);
  const [falloComposicion, setFalloComposicion] = useState(false);
  const [actividades, setActividades] = useState<Opcion[]>([]);
  const [variantes, setVariantes] = useState<Articulo[] | null>(null);
  const [padre, setPadre] = useState<Articulo | null>(null);

  const maestroUnidades = useUnidades();
  const unidades = maestroUnidades ?? [];
  // Un artículo nuevo se cuenta en la unidad de los ajustes de la empresa, si no se elige otra.
  useEffect(() => {
    const porDefecto = maestroUnidades?.find((u) => u.porDefecto)?.codigo;
    if (!articulo && porDefecto) setForm((f) => (f.unidad ? f : { ...f, unidad: porDefecto }));
  }, [articulo, maestroUnidades]);

  const id = editando?.id;
  useEffect(() => {
    if (articulo) return;
    // El código lleva el prefijo de su familia.
    let vigente = true;
    api.get<{ codigo: string }>(`/productos/siguiente-codigo${form.familiaId ? `?familiaId=${form.familiaId}` : ""}`)
      .then((r) => vigente && setSiguienteCodigo(r?.codigo ?? ""))
      .catch(() => vigente && setSiguienteCodigo(""));
    return () => {
      vigente = false;
    };
  }, [articulo, form.familiaId]);
  useEffect(() => {
    lista<FamiliaArticulo>("/familias").then(setFamilias);
    lista<Opcion>("/proveedores?incluirInactivos=true").then(setProveedores);
    lista<Opcion>("/actividades").then(setActividades);
  }, []);
  // La composición se lee aparte: la del artículo, o la del que se copia. Hasta leerla no se guarda (no se borraría sin querer).
  const deQuien = articulo?.id ?? copiaDe?.id;
  useEffect(() => {
    if (!deQuien) return;
    let vigente = true;
    api.get<Composicion>(`/productos/${deQuien}/composicion`)
      .then((c) => {
        if (!vigente) return;
        if (articulo) setComposicion(c);
        setComposicionLeida(true);
        setForm((f) => ({ ...f, componentes: filasComposicion(c) }));
      })
      .catch(() => vigente && setFalloComposicion(true));
    return () => {
      vigente = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [deQuien]);
  useEffect(() => {
    if (!id) return;
    lista<HistoricoPrecio>(`/productos/${id}/precios`).then(setHistorico);
    lista<MovimientoStock>(`/productos/${id}/stock`).then(setMovimientos);
    lista<Articulo>(`/productos/${id}/variantes`).then(setVariantes);
  }, [id]);
  useEffect(() => {
    const padreId = editando?.productoPadreId;
    if (!padreId) return setPadre(null);
    api.get<Articulo>(`/productos/${padreId}`).then(setPadre).catch(() => setPadre(null));
  }, [editando?.productoPadreId]);

  const adicionales = useCamposPersonalizados("articulo", id);
  const obligatorios = useObligatoriosEstandar("articulo");
  const baja = useBajaTercero({
    recurso: "productos",
    articulo: "el artículo",
    tercero: editando,
    onEstado: setEditando,
    onEliminado: (mensaje) => onGuardado(undefined, mensaje),
    onCambio,
  });
  const puedeEditar = sesion.tienePermiso("producto.gestionar");

  const set = <K extends keyof FormularioArticulo>(campo: K, valor: FormularioArticulo[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  function elegirClase(clase: ClaseArticulo) {
    setForm((f) => ({ ...f, clase, ...(clase === "Servicio" ? { controlarStock: false, seguimiento: "Ninguno" as SeguimientoArticulo } : {}) }));
  }

  // Un artículo nuevo sin IVA elegido toma el de su familia o, sin él, el general de la empresa.
  const familia = familias.find((f) => f.id === form.familiaId);
  const contables = useCuentasContables({ recurso: "productos", id, copiaDe: copiaDe?.id, familia, familiaGuardada: editando?.familiaId });
  const deFamilia = familia?.efectivos;
  const ivaVenta = form.codigoIva || deFamilia?.codigoIva || general;
  const ivaPropuesto = editando ? undefined : deFamilia?.codigoIva ? `El de la familia (${deFamilia.codigoIva})` : `El general de la empresa (${general})`;
  const porcentajeIva = impuestos.find((i) => i.codigo === ivaVenta)?.porcentaje ?? editando?.porcentajeIva ?? 21;
  const venta = numeroDeTexto(form.precioUnitario);
  const coste = numeroDeTexto(form.precioCompra) ?? 0;
  const pvp = conIva(venta, porcentajeIva);
  const margenVenta = margen(venta, coste);
  const esServicio = form.clase === "Servicio";

  /** Un artículo nuevo toma lo que fija su familia; a uno que ya existe se le propone. */
  function elegirFamilia(familiaId: string) {
    const nueva = familias.find((f) => f.id === familiaId)?.efectivos;
    const unidad = maestroUnidades?.find((u) => u.porDefecto)?.codigo ?? "";
    setForm((f) => (editando ? { ...f, familiaId } : conFamilia(f, familiaId, deFamilia, nueva, unidad)));
  }
  const diferencias = editando && form.familiaId && form.familiaId !== (editando.familiaId ?? "") ? diferenciasConFamilia(form, deFamilia, proveedores) : [];
  const precioObjetivo = deFamilia?.margenObjetivo && coste > 0 ? precioConMargen(coste, deFamilia.margenObjetivo) : null;

  /** Escribir el PVP con IVA calcula el precio sin IVA. */
  function setPvp(texto: string) {
    const n = numeroDeTexto(texto);
    if (n !== null) set("precioUnitario", String(sinIva(n, porcentajeIva)).replace(".", ","));
  }

  async function guardar() {
    let datos: ReturnType<typeof cuerpoArticulo>;
    let niveles: ReturnType<typeof cuerpoNiveles>;
    let lineasProveedores: ReturnType<typeof cuerpoProveedores>;
    let componentes: ReturnType<typeof cuerpoComposicion>;
    try {
      datos = cuerpoArticulo(form);
      niveles = cuerpoNiveles(form);
      lineasProveedores = cuerpoProveedores(form);
      componentes = cuerpoComposicion(form);
    } catch (e) {
      if (e instanceof ErrorArticulo) throw new ErrorFicha(e.message, e.pestana);
      throw e;
    }
    if (copiaDe && !composicionLeida && !falloComposicion) throw new ErrorFicha("Aún se está leyendo la composición del artículo que copias: guarda de nuevo en un momento.", "composicion");
    const falta = faltaObligatorio(
      obligatorios,
      { referencia: form.referencia || siguienteCodigo || editando?.referencia, familia: form.familiaId, proveedor: form.proveedorHabitualId, codigo_barras: form.codigosBarras.find((c) => c.codigo.trim())?.codigo ?? "" },
      { referencia: "datos", familia: "datos", proveedor: "proveedores", codigo_barras: "unidades" },
    );
    if (falta) throw new ErrorFicha(falta.mensaje, falta.pestana);
    const falloCuentas = contables.revisar();
    if (falloCuentas) throw new ErrorFicha(falloCuentas, "contabilidad");
    const falloAdicionales = adicionales.revisar();
    if (falloAdicionales) throw new ErrorFicha(falloAdicionales.mensaje, falloAdicionales.pestana);

    let guardado: Articulo | undefined;
    try {
      if (editando) {
        const { stockInicial: _, ...cambios } = datos;
        guardado = await api.put<Articulo>(`/productos/${editando.id}`, cambios);
      } else {
        // Lo de la familia ya está puesto en la ficha: lo que se ha quitado no tiene que volver.
        guardado = await api.post<Articulo>("/productos", { ...datos, heredarDeFamilia: false });
      }
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaArticulo(mensaje));
    }

    // Reposición, proveedores, composición, cuentas y datos adicionales van aparte: si falla uno, la ficha queda guardada y abierta para corregirlo.
    const idGuardado = guardado?.id ?? editando?.id;
    const pasos: [() => Promise<unknown>, string, string][] = [];
    if (idGuardado) {
      const base = editando ?? guardado;
      if (!base || cambianNiveles(base, form)) pasos.push([() => api.put(`/productos/${idGuardado}/niveles-stock`, niveles), "almacen", "su reposición"]);
      if (!base || cambianProveedores(base, form)) pasos.push([() => api.put(`/productos/${idGuardado}/proveedores`, lineasProveedores), "proveedores", "sus proveedores"]);
      if ((!deQuien || composicionLeida) && cambiaComposicion(composicion, form)) {
        pasos.push([
          async () => setComposicion(await api.put<Composicion>(`/productos/${idGuardado}/composicion`, componentes)),
          "composicion",
          "su composición",
        ]);
      }
      pasos.push([() => contables.guardar(idGuardado), "contabilidad", "sus cuentas contables"]);
      pasos.push([() => adicionales.guardar(idGuardado), "adicionales", "sus datos adicionales"]);
    }
    for (const [paso, pestanaPaso, que] of pasos) {
      try {
        await paso();
      } catch (e) {
        const mensaje = e instanceof Error ? e.message : `No se pudo guardar ${que}.`;
        if (!editando && guardado?.id) {
          setEditando(guardado);
          // Lo escrito se conserva: aún falta por guardar.
          const { referencia } = guardado;
          setForm((f) => ({ ...f, referencia, stockInicial: "" }));
        }
        onCambio();
        throw new ErrorFicha(editando ? mensaje : `Artículo dado de alta, pero falta guardar ${que}: ${mensaje}`, pestanaPaso);
      }
    }
    onGuardado(guardado ?? editando ?? undefined, editando ? "Artículo guardado." : `Artículo ${guardado?.referencia ?? ""} dado de alta.`.replace("  ", " "));
  }

  const titulo = editando ? editando.nombre : "Nuevo artículo";
  const subtitulo = editando ? (
    <>
      <span className="mono">Artículo {editando.referencia}</span>
      <span>· {nombreClase(editando.clase)}</span>
      {editando.familia && <span>· {editando.familia}</span>}
      {!editando.seVende && <span className="pill">No se vende</span>}
      {!editando.seCompra && <span className="pill">No se compra</span>}
      {editando.esPlantilla && <span className="pill">Con variantes</span>}
      {editando.productoPadreId && <span className="pill">Variante</span>}
      {editando.activo === false && <span className="pill err">De baja</span>}
    </>
  ) : siguienteCodigo ? (
    <span className="mono">Código {form.referencia.trim() || siguienteCodigo}</span>
  ) : undefined;

  const opcionesFamilia: Opcion[] = useMemo(
    () => familias.map((f) => ({ id: f.id, nombre: f.rutaCompleta || f.nombre, activo: f.activo })),
    [familias],
  );

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="ficha-columnas">
          <div className="rejilla">
            <Campo etiqueta="Código" id="ar_codigo" ancho={2}>
              <input id="ar_codigo" className="mono" maxLength={40} value={form.referencia} placeholder={siguienteCodigo}
                onChange={(e) => set("referencia", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre" id="ar_nombre" ancho={4} obligatorio>
              <input id="ar_nombre" maxLength={200} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="Clase" id="ar_clase" ancho={3}>
              <select id="ar_clase" value={form.clase} title={CLASES_ARTICULO.find((c) => c.valor === form.clase)?.ayuda}
                onChange={(e) => elegirClase(e.target.value as ClaseArticulo)}>
                {CLASES_ARTICULO.map((c) => (
                  <option key={c.valor} value={c.valor}>{c.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta="Familia" id="ar_familia" ancho={3}>
              <SelectorMaestro id="ar_familia" valor={form.familiaId} opciones={opcionesFamilia} onCambio={elegirFamilia} vacioTexto="Sin familia" />
            </Campo>
            {diferencias.length > 0 && (
              <p className="aviso nota-fila" role="note">
                <span>{familia?.nombre} lleva {diferencias.map((d) => `${d.nombre.toLowerCase()}: ${d.texto}`).join("; ")}.</span>
                <button type="button" className="btn small secondary" onClick={() => setForm((f) => diferencias.reduce((x, d) => ({ ...x, ...d.cambio }), f))}>
                  Poner lo de la familia
                </button>
              </p>
            )}
            {(actividades.length > 0 || form.actividadNegocioId) && (
              <Campo etiqueta="Actividad de negocio" id="ar_actividad" ancho={6}>
                <SelectorMaestro id="ar_actividad" valor={form.actividadNegocioId} opciones={actividades} onCambio={(v) => set("actividadNegocioId", v)}
                  vacioTexto="Sin actividad" />
              </Campo>
            )}
            <Campo etiqueta="Descripción corta" id="ar_corta" ancho={3}>
              <input id="ar_corta" maxLength={40} value={form.descripcionCorta} onChange={(e) => set("descripcionCorta", e.target.value)} />
            </Campo>
            <Campo etiqueta="Alias de búsqueda" id="ar_alias" ancho={3}>
              <input id="ar_alias" maxLength={60} value={form.alias} onChange={(e) => set("alias", e.target.value)} />
            </Campo>
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="ar_vende">
                <input id="ar_vende" type="checkbox" checked={form.seVende} onChange={(e) => set("seVende", e.target.checked)} />
                Se vende
              </label>
            </div>
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="ar_compra">
                <input id="ar_compra" type="checkbox" checked={form.seCompra} onChange={(e) => set("seCompra", e.target.checked)} />
                Se compra
              </label>
            </div>
            {(!form.seVende || !form.seCompra) && (
              <p className="nota-campo nota-fila">
                {!form.seVende && !form.seCompra
                  ? "No saldrá en documentos de venta ni de compra."
                  : !form.seVende
                    ? "No saldrá en presupuestos, pedidos de venta, facturas ni tickets."
                    : "No saldrá en pedidos de compra."}
              </p>
            )}
            <Campo etiqueta="Descripción comercial" id="ar_desc" ancho={6}>
              <textarea id="ar_desc" rows={4} maxLength={4000} value={form.descripcion} onChange={(e) => set("descripcion", e.target.value)} />
            </Campo>
          </div>
          <div className="lado">
            <ImagenArticulo articulo={editando} puedeEditar={puedeEditar} onCambio={(a) => {
              setEditando((e) => (e ? { ...e, tieneImagen: a.tieneImagen } : e));
              onCambio();
            }} />
          </div>
        </div>
      ),
    },
    {
      id: "precios",
      titulo: "Precios",
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Precio de venta sin IVA" id="ar_venta">
              <input id="ar_venta" className="num" inputMode="decimal" value={form.precioUnitario} onChange={(e) => set("precioUnitario", e.target.value)} />
            </Campo>
            <Campo etiqueta="IVA" id="ar_iva">
              <SelectorIva id="ar_iva" valor={form.codigoIva} opciones={impuestosDeVenta(impuestos)} vacio={ivaPropuesto} onCambio={(v) => set("codigoIva", v)} />
            </Campo>
            <Campo etiqueta="PVP con IVA" id="ar_pvp">
              <input id="ar_pvp" key={`${form.precioUnitario}|${porcentajeIva}`} className="num" inputMode="decimal"
                defaultValue={pvp === null ? "" : String(pvp).replace(".", ",")} onBlur={(e) => setPvp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Precio de compra" id="ar_coste">
              <input id="ar_coste" className="num" inputMode="decimal" value={form.precioCompra} onChange={(e) => set("precioCompra", e.target.value)} />
            </Campo>
          </div>
          <div className="cifras-riesgo" aria-label="Resumen de precios">
            <div className="cifra-riesgo">
              <span className="cifra-titulo">Margen sobre venta</span>
              <span className={`cifra-valor${margenVenta !== null && margenVenta < 0 ? " neg" : ""}`}>{margenVenta === null ? "—" : `${margenVenta.toLocaleString("es-ES")} %`}</span>
              <span className="cifra-detalle">{venta ? `${eurPrecio((venta ?? 0) - coste)} por ${form.unidad || "ud"}` : "Sin precio de venta"}</span>
            </div>
            {!!deFamilia?.margenObjetivo && (
              <div className="cifra-riesgo">
                <span className="cifra-titulo">Margen objetivo de {familia?.nombre}</span>
                <span className="cifra-valor">{deFamilia.margenObjetivo.toLocaleString("es-ES")} %</span>
                <span className="cifra-detalle">
                  {precioObjetivo === null ? "Pon el precio de compra para calcular el de venta" : precioObjetivo === venta ? "Es el precio que tiene" : (
                    <button type="button" className="btn small secondary" onClick={() => set("precioUnitario", String(precioObjetivo).replace(".", ","))}>
                      Vender a {eurPrecio(precioObjetivo)}
                    </button>
                  )}
                </span>
              </div>
            )}
            {(form.unidadVenta || form.unidadCompra) && (
              <div className="cifra-riesgo">
                <span className="cifra-titulo">Por envase</span>
                <span className="cifra-valor">{eurPrecio((venta ?? 0) * factorDe(form, form.unidadVenta))}</span>
                <span className="cifra-detalle">
                  venta por {form.unidadVenta || form.unidad}; compra {eurPrecio(coste * factorDe(form, form.unidadCompra))} por {form.unidadCompra || form.unidad}
                </span>
              </div>
            )}
          </div>
          <h3 className="seccion-ficha">Histórico de precios</h3>
          {!editando ? (
            <p className="vacio-ficha">El histórico empieza al dar de alta el artículo.</p>
          ) : historico === null ? (
            <p className="vacio-ficha">Cargando…</p>
          ) : historico.length === 0 ? (
            <p className="vacio-ficha">Sin cambios de precio.</p>
          ) : (
            <table className="tabla-ficha" aria-label="Histórico de precios">
              <thead>
                <tr><th>Fecha</th><th className="num">Venta</th><th className="num">Compra</th><th className="num">Margen</th></tr>
              </thead>
              <tbody>
                {historico.map((h) => (
                  <tr key={h.registradoEn}>
                    <td>{fecha(h.registradoEn)}</td>
                    <td className="num">{eurPrecio(h.precioVenta)}</td>
                    <td className="num">{eurPrecio(h.precioCompra)}</td>
                    <td className="num">{(() => { const m = margen(h.precioVenta, h.precioCompra); return m === null ? "—" : `${m.toLocaleString("es-ES")} %`; })()}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </>
      ),
    },
    {
      id: "fiscal",
      titulo: "Fiscal",
      contenido: <FiscalArticulo form={form} onForm={setForm} impuestos={impuestos} familia={familia} nuevo={!editando} ivaVenta={ivaVenta} vacioVenta={ivaPropuesto} />,
    },
    { id: "contabilidad", titulo: "Contabilidad", contenido: <CuentasContables estado={contables} clase={form.clase} /> },
    {
      id: "unidades",
      titulo: "Unidades y logística",
      contenido: (
        <>
          <UnidadesArticulo form={form} onForm={setForm} unidades={unidades} baseGuardada={editando?.unidad} />
          <div className="rejilla">
            <h3 className="seccion-ficha">Identificación comercial</h3>
            <Campo etiqueta="Marca" id="ar_marca">
              <input id="ar_marca" maxLength={80} value={form.marca} onChange={(e) => set("marca", e.target.value)} />
            </Campo>
            <Campo etiqueta="Fabricante" id="ar_fabricante">
              <input id="ar_fabricante" maxLength={120} value={form.fabricante} onChange={(e) => set("fabricante", e.target.value)} />
            </Campo>
            {!esServicio && (
              <>
                <h3 className="seccion-ficha">Pesos y medidas</h3>
                <Campo etiqueta="Peso neto (kg)" id="ar_pneto" ancho={1}>
                  <input id="ar_pneto" className="num" inputMode="decimal" value={form.pesoNeto} onChange={(e) => set("pesoNeto", e.target.value)} />
                </Campo>
                <Campo etiqueta="Peso bruto (kg)" id="ar_pbruto" ancho={1}>
                  <input id="ar_pbruto" className="num" inputMode="decimal" value={form.pesoBruto} onChange={(e) => set("pesoBruto", e.target.value)} />
                </Campo>
                <Campo etiqueta="Alto (cm)" id="ar_alto" ancho={1}>
                  <input id="ar_alto" className="num" inputMode="decimal" value={form.alto} onChange={(e) => set("alto", e.target.value)} />
                </Campo>
                <Campo etiqueta="Ancho (cm)" id="ar_ancho" ancho={1}>
                  <input id="ar_ancho" className="num" inputMode="decimal" value={form.ancho} onChange={(e) => set("ancho", e.target.value)} />
                </Campo>
                <Campo etiqueta="Fondo (cm)" id="ar_fondo" ancho={1}>
                  <input id="ar_fondo" className="num" inputMode="decimal" value={form.fondo} onChange={(e) => set("fondo", e.target.value)} />
                </Campo>
                <h3 className="seccion-ficha">Comercio exterior</h3>
                <Campo etiqueta="País de origen" id="ar_pais" ancho={1}>
                  <input id="ar_pais" className="mono" maxLength={2} value={form.paisOrigen} onChange={(e) => set("paisOrigen", e.target.value.toUpperCase())} />
                </Campo>
                <Campo etiqueta="Código Intrastat (NC)" id="ar_nc">
                  <input id="ar_nc" className="mono" maxLength={20} value={form.codigoIntrastat} onChange={(e) => set("codigoIntrastat", e.target.value)} />
                </Campo>
              </>
            )}
          </div>
        </>
      ),
    },
    ...(esServicio
      ? []
      : [
          {
            id: "almacen",
            titulo: "Almacén",
            contenido: (
              <>
                <div className="rejilla">
                  <div className="campo ancho-3 campo-casilla">
                    <label className="casilla" htmlFor="ar_stock">
                      <input id="ar_stock" type="checkbox" checked={form.controlarStock} onChange={(e) => set("controlarStock", e.target.checked)} />
                      Controlar stock
                    </label>
                  </div>
                  <Campo etiqueta="Trazabilidad" id="ar_seg" ancho={3}>
                    <select id="ar_seg" value={form.seguimiento} onChange={(e) => set("seguimiento", e.target.value as SeguimientoArticulo)}>
                      {SEGUIMIENTOS.map((s) => (
                        <option key={s.valor} value={s.valor}>{s.nombre}</option>
                      ))}
                    </select>
                  </Campo>
                  {!editando && form.controlarStock && (
                    <Campo etiqueta="Stock inicial" id="ar_inicial">
                      <input id="ar_inicial" className="num" inputMode="decimal" value={form.stockInicial} onChange={(e) => set("stockInicial", e.target.value)} />
                    </Campo>
                  )}
                  <h3 className="seccion-ficha">Reposición</h3>
                  <Campo etiqueta="Stock mínimo" id="ar_min" ancho={1}>
                    <input id="ar_min" className="num" inputMode="decimal" value={form.stockMinimo} onChange={(e) => set("stockMinimo", e.target.value)} />
                  </Campo>
                  <Campo etiqueta="Stock máximo" id="ar_max" ancho={1}>
                    <input id="ar_max" className="num" inputMode="decimal" value={form.stockMaximo} onChange={(e) => set("stockMaximo", e.target.value)} />
                  </Campo>
                  <Campo etiqueta="Stock de seguridad" id="ar_seguridad" ancho={1}>
                    <input id="ar_seguridad" className="num" inputMode="decimal" value={form.stockSeguridad} onChange={(e) => set("stockSeguridad", e.target.value)} />
                  </Campo>
                  <Campo etiqueta="Plazo de entrega (días)" id="ar_plazo" ancho={1}>
                    <input id="ar_plazo" className="num" inputMode="numeric" value={form.plazoEntregaDias} onChange={(e) => set("plazoEntregaDias", e.target.value)} />
                  </Campo>
                </div>
                {editando && editando.controlarStock && (
                  <>
                    <h3 className="seccion-ficha">Existencias en esta empresa: {cantidadCon(editando.stock, editando.unidad)}</h3>
                    {movimientos === null ? (
                      <p className="vacio-ficha">Cargando…</p>
                    ) : movimientos.length === 0 ? (
                      <p className="vacio-ficha">Sin movimientos de stock.</p>
                    ) : (
                      <table className="tabla-ficha" aria-label="Movimientos de stock">
                        <thead>
                          <tr><th>Fecha</th><th>Movimiento</th><th className="num">Cantidad</th><th className="num">Stock</th><th>Motivo</th></tr>
                        </thead>
                        <tbody>
                          {movimientos.slice(0, 50).map((m, i) => (
                            <tr key={`${m.fecha}-${i}`}>
                              <td>{fecha(m.fecha)}</td>
                              <td>{m.tipo}</td>
                              <td className="num">{cantidad(m.cantidad)}</td>
                              <td className="num">{cantidad(m.stockResultante)}</td>
                              <td>{m.motivo ?? ""}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    )}
                  </>
                )}
              </>
            ),
          },
        ]),
    {
      id: "proveedores",
      titulo: "Proveedores",
      contenido: (
        <PestanaProveedores form={form} proveedores={proveedores} onHabitual={(v) => set("proveedorHabitualId", v)}
          onFilas={(filas) => set("proveedores", filas)} />
      ),
    },
    {
      id: "composicion",
      titulo: "Composición",
      contenido: (
        <PestanaComposicion articuloId={editando?.id} filas={form.componentes} leida={composicion}
          cargando={!!deQuien && !composicionLeida} fallo={falloComposicion} precioVenta={venta} soloLectura={!puedeEditar}
          onFilas={(filas) => set("componentes", filas)} onUsarCoste={(coste) => set("precioCompra", String(coste).replace(".", ","))}
          onAbrirArticulo={onAbrirArticulo} />
      ),
    },
    ...(editando
      ? [{
          id: "variantes",
          titulo: "Variantes",
          contenido: (
            <PestanaVariantes articulo={editando} padre={padre} variantes={variantes} puedeEditar={puedeEditar} onAbrirArticulo={onAbrirArticulo}
              onCreada={(v) => {
                setVariantes((l) => [...(l ?? []), v]);
                setEditando((e) => (e ? { ...e, esPlantilla: true } : e));
                onCambio();
              }} />
          ),
        }]
      : []),
    ...(adicionales.campos.length > 0
      ? [{ id: "adicionales", titulo: "Datos adicionales", contenido: <PestanaCamposPersonalizados estado={adicionales} prefijo="ar" /> }]
      : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="ar_obs" ancho={6}>
            <textarea id="ar_obs" rows={5} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="ar" />}
        </div>
      ),
    },
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar}
        acciones={editando && onDuplicar && puedeEditar ? (
          <>
            <button type="button" className="btn small terciario" onClick={() => onDuplicar(editando)}>Duplicar</button>
            {baja.acciones}
          </>
        ) : baja.acciones}
        soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {baja.dialogo}
    </>
  );
}

/** Imagen del artículo: se ve, se cambia (PNG, JPEG o WebP de hasta 1 MB) o se quita al momento, sin esperar a Guardar. */
function ImagenArticulo({ articulo, puedeEditar, onCambio }: { articulo: Articulo | null; puedeEditar: boolean; onCambio: (a: Articulo) => void }) {
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [ocupado, setOcupado] = useState(false);
  const [version, setVersion] = useState(0);
  const entrada = useRef<HTMLInputElement>(null);
  const id = articulo?.id;
  const tiene = articulo?.tieneImagen ?? false;

  useEffect(() => {
    if (!id || !tiene) return setUrl(null);
    let vigente = true;
    let creada: string | null = null;
    fetch(`/productos/${id}/imagen`, { headers: sesion.token ? { Authorization: `Bearer ${sesion.token}` } : {} })
      .then((r) => (r.ok ? r.blob() : null))
      .then((b) => {
        if (!vigente || !b) return;
        creada = URL.createObjectURL(b);
        setUrl(creada);
      })
      .catch(() => vigente && setUrl(null));
    return () => {
      vigente = false;
      if (creada) URL.revokeObjectURL(creada);
    };
  }, [id, tiene, version]);

  async function subir(fichero: File | undefined) {
    if (!fichero || !id) return;
    setError("");
    if (fichero.size > 1024 * 1024) return setError("La imagen ocupa más de 1 MB: redúcela antes de subirla.");
    setOcupado(true);
    try {
      const actualizado = await api.put<Articulo>(`/productos/${id}/imagen`, { base64: await leerImagen(fichero) });
      onCambio(actualizado);
      setVersion((v) => v + 1);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo subir la imagen.");
    } finally {
      setOcupado(false);
      if (entrada.current) entrada.current.value = "";
    }
  }

  async function quitar() {
    if (!id) return;
    setOcupado(true);
    try {
      onCambio(await api.del<Articulo>(`/productos/${id}/imagen`));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo quitar la imagen.");
    } finally {
      setOcupado(false);
    }
  }

  return (
    <div className="imagen-articulo">
      <h3 className="seccion-ficha">Imagen</h3>
      <div className="marco-imagen">
        {url ? <img src={url} alt={`Imagen de ${articulo?.nombre ?? "el artículo"}`} /> : <span>{articulo ? "Sin imagen" : "Podrás añadirla al guardar"}</span>}
      </div>
      {articulo && puedeEditar && (
        <div className="pie-lista">
          <input ref={entrada} type="file" accept="image/png,image/jpeg,image/webp" hidden aria-label="Elegir imagen" onChange={(e) => subir(e.target.files?.[0])} />
          <button type="button" className="btn small secondary" disabled={ocupado} onClick={() => entrada.current?.click()}>
            {tiene ? "Cambiar imagen" : "Añadir imagen"}
          </button>
          {tiene && <button type="button" className="btn small ghost" disabled={ocupado} onClick={quitar}>Quitar</button>}
        </div>
      )}
      {error && <p className="ayuda-error" role="alert">{error}</p>}
    </div>
  );
}

/** Proveedor habitual y proveedores del artículo con sus condiciones (precio, plazo, su referencia, cantidad mínima). */
function PestanaProveedores({ form, proveedores, onHabitual, onFilas }: {
  form: FormularioArticulo;
  proveedores: Opcion[];
  onHabitual: (id: string) => void;
  onFilas: (filas: FilaProveedor[]) => void;
}) {
  const cambiar = (clave: string, cambio: Partial<FilaProveedor>) =>
    onFilas(form.proveedores.map((p) => (p.clave === clave ? { ...p, ...cambio } : cambio.preferente ? { ...p, preferente: false } : p)));
  const anadir = () =>
    onFilas([...form.proveedores, { clave: nuevaClave(), proveedorId: "", precioCompra: form.precioCompra, plazoEntregaDias: "", referenciaProveedor: "", cantidadMinima: "", preferente: form.proveedores.length === 0 }]);
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Proveedor habitual" id="ar_habitual" ancho={4}>
          <SelectorMaestro id="ar_habitual" valor={form.proveedorHabitualId} opciones={proveedores} onCambio={onHabitual} vacioTexto="Sin proveedor habitual" />
        </Campo>
      </div>
      <h3 className="seccion-ficha">Condiciones por proveedor</h3>
      {form.proveedores.length === 0 ? (
        <p className="vacio-ficha">Sin proveedores. Añade quién lo sirve, a qué precio y en qué plazo.</p>
      ) : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Proveedores del artículo">
            <thead>
              <tr>
                <th>Proveedor</th>
                <th>Su referencia</th>
                <th className="num">Precio</th>
                <th className="num">Plazo (días)</th>
                <th className="num">Cantidad mínima</th>
                <th className="col-marca">Preferente</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {form.proveedores.map((p, i) => (
                <tr key={p.clave}>
                  <td className="col-texto">
                    <SelectorMaestro id={`ar_prov_${i}`} etiqueta={`Proveedor ${i + 1}`} valor={p.proveedorId} opciones={proveedores} onCambio={(v) => cambiar(p.clave, { proveedorId: v })} vacioTexto="Elige proveedor" />
                  </td>
                  <td>
                    <input aria-label={`Referencia del proveedor ${i + 1}`} className="mono" maxLength={60} size={12} value={p.referenciaProveedor}
                      onChange={(e) => cambiar(p.clave, { referenciaProveedor: e.target.value })} />
                  </td>
                  <td>
                    <input aria-label={`Precio del proveedor ${i + 1}`} className="num" inputMode="decimal" size={8} value={p.precioCompra}
                      onChange={(e) => cambiar(p.clave, { precioCompra: e.target.value })} />
                  </td>
                  <td>
                    <input aria-label={`Plazo del proveedor ${i + 1}`} className="num" inputMode="numeric" size={4} value={p.plazoEntregaDias}
                      onChange={(e) => cambiar(p.clave, { plazoEntregaDias: e.target.value })} />
                  </td>
                  <td>
                    <input aria-label={`Cantidad mínima del proveedor ${i + 1}`} className="num" inputMode="decimal" size={6} value={p.cantidadMinima}
                      onChange={(e) => cambiar(p.clave, { cantidadMinima: e.target.value })} />
                  </td>
                  <td className="col-marca">
                    <input type="checkbox" aria-label={`Proveedor ${i + 1} preferente`} checked={p.preferente} onChange={(e) => cambiar(p.clave, { preferente: e.target.checked })} />
                  </td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small ghost" aria-label={`Quitar el proveedor ${i + 1}`}
                      onClick={() => onFilas(form.proveedores.filter((x) => x.clave !== p.clave))}>Quitar</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={anadir}>+ Añadir proveedor</button>
      </div>
    </>
  );
}

interface ArticuloComponente {
  id: string;
  referencia: string;
  nombre: string;
  unidad: string;
  precioCompra: number;
  activo?: boolean;
}

/** Composición o escandallo: de qué artículos se compone, en qué cantidad y cuánto cuestan (coste de compra × cantidad). */
function PestanaComposicion({ articuloId, filas, leida, cargando, fallo, precioVenta, soloLectura, onFilas, onUsarCoste, onAbrirArticulo }: {
  articuloId?: string;
  filas: FilaComponente[];
  leida: Composicion | null;
  cargando: boolean;
  fallo: boolean;
  precioVenta: number | null;
  soloLectura: boolean;
  onFilas: (filas: FilaComponente[]) => void;
  onUsarCoste: (coste: number) => void;
  onAbrirArticulo?: (id: string) => void;
}) {
  const [articulos, setArticulos] = useState<ArticuloComponente[]>([]);
  useEffect(() => {
    lista<ArticuloComponente>("/productos").then(setArticulos);
  }, []);

  // Los componentes ya guardados que no están en el catálogo activo (de baja) se conservan con los datos leídos.
  const porId = useMemo(() => {
    const m = new Map<string, ArticuloComponente>();
    for (const c of leida?.componentes ?? []) {
      m.set(c.componenteId, { id: c.componenteId, referencia: "", nombre: c.nombre, unidad: c.unidad, precioCompra: c.costeUnitario, activo: false });
    }
    for (const a of articulos) m.set(a.id, a);
    if (articuloId) m.delete(articuloId);
    return m;
  }, [articulos, leida, articuloId]);
  const opciones: Opcion[] = useMemo(
    () => [...porId.values()].map((a) => ({ id: a.id, nombre: a.nombre, codigo: a.referencia || undefined, activo: a.activo })),
    [porId],
  );

  if (fallo) return <p className="ayuda-error" role="alert">No se pudo leer la composición: vuelve a abrir la ficha para cambiarla.</p>;
  if (cargando) return <p className="vacio-ficha">Cargando…</p>;

  const cambiar = (clave: string, cambio: Partial<FilaComponente>) => onFilas(filas.map((f) => (f.clave === clave ? { ...f, ...cambio } : f)));
  const costeDe = (f: FilaComponente) => Math.round((porId.get(f.componenteId)?.precioCompra ?? 0) * (numeroDeTexto(f.cantidad) ?? 0) * 100) / 100;
  const total = Math.round(filas.reduce((t, f) => t + costeDe(f), 0) * 100) / 100;
  const margenCompuesto = margen(precioVenta, total);

  return (
    <>
      {filas.length === 0 ? (
        <p className="vacio-ficha">Artículo simple. Añade componentes si se fabrica, se confecciona o se vende como lote de otros artículos.</p>
      ) : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Composición">
            <thead>
              <tr><th>Componente</th><th className="num">Cantidad</th><th>Unidad</th><th className="num">Coste unitario</th><th className="num">Coste</th><th /></tr>
            </thead>
            <tbody>
              {filas.map((f, i) => {
                const a = porId.get(f.componenteId);
                return (
                  <tr key={f.clave}>
                    <td className="col-texto">
                      <SelectorMaestro id={`ar_comp_${i}`} etiqueta={`Componente ${i + 1}`} valor={f.componenteId} opciones={opciones}
                        onCambio={(v) => cambiar(f.clave, { componenteId: v })} vacioTexto="Elige artículo" />
                    </td>
                    <td>
                      <input aria-label={`Cantidad del componente ${i + 1}`} className="num" inputMode="decimal" size={8} value={f.cantidad}
                        onChange={(e) => cambiar(f.clave, { cantidad: e.target.value })} />
                    </td>
                    <td>{a?.unidad ?? ""}</td>
                    <td className="num">{a ? eurPrecio(a.precioCompra) : "—"}</td>
                    <td className="num">{eurPrecio(costeDe(f))}</td>
                    <td className="acciones-fila">
                      {onAbrirArticulo && a && <button type="button" className="btn small ghost" aria-label={`Abrir el componente ${i + 1}`} onClick={() => onAbrirArticulo(a.id)}>Abrir</button>}
                      <button type="button" className="btn small ghost" aria-label={`Quitar el componente ${i + 1}`} onClick={() => onFilas(filas.filter((x) => x.clave !== f.clave))}>Quitar</button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
            <tfoot>
              <tr className="fila-total">
                <td colSpan={4}>Coste del compuesto{margenCompuesto !== null && ` (margen ${margenCompuesto.toLocaleString("es-ES")} % sobre la venta)`}</td>
                <td className="num">{eurPrecio(total)}</td>
                <td />
              </tr>
            </tfoot>
          </table>
        </div>
      )}
      {!soloLectura && (
        <div className="pie-lista">
          <button type="button" className="btn small secondary" onClick={() => onFilas([...filas, { clave: nuevaClave(), componenteId: "", cantidad: "1" }])}>+ Añadir componente</button>
          {total > 0 && <button type="button" className="btn small ghost" onClick={() => onUsarCoste(total)}>Usar como precio de compra</button>}
        </div>
      )}
    </>
  );
}

/** Variantes (talla, color…) de un artículo plantilla, o la plantilla de la que sale una variante; se crean desde aquí. */
function PestanaVariantes({ articulo, padre, variantes, puedeEditar, onAbrirArticulo, onCreada }: {
  articulo: Articulo;
  padre: Articulo | null;
  variantes: Articulo[] | null;
  puedeEditar: boolean;
  onAbrirArticulo?: (id: string) => void;
  onCreada: (v: Articulo) => void;
}) {
  const [atributos, setAtributos] = useState<{ clave: string; nombre: string; valor: string }[]>([{ clave: nuevaClave(), nombre: "", valor: "" }]);
  const [codigo, setCodigo] = useState("");
  const [error, setError] = useState("");
  const [ocupado, setOcupado] = useState(false);

  if (articulo.productoPadreId) {
    return (
      <p className="vacio-ficha">
        Es la variante «{articulo.variante}» de{" "}
        {padre ? (onAbrirArticulo ? <button type="button" className="enlace" onClick={() => onAbrirArticulo(padre.id)}>{padre.referencia} {padre.nombre}</button> : `${padre.referencia} ${padre.nombre}`) : "otro artículo"}.
      </p>
    );
  }

  async function crear() {
    const validos = atributos.filter((a) => a.nombre.trim() && a.valor.trim()).map((a) => ({ nombre: a.nombre.trim(), valor: a.valor.trim() }));
    if (validos.length === 0) return setError("Indica al menos un atributo con su valor (p. ej. Talla: M).");
    setOcupado(true);
    setError("");
    try {
      const v = await api.post<Articulo>(`/productos/${articulo.id}/variantes`, { atributos: validos, referencia: codigo.trim() || null });
      onCreada(v);
      setAtributos(atributos.map((a) => ({ ...a, valor: "" })));
      setCodigo("");
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo crear la variante.");
    } finally {
      setOcupado(false);
    }
  }

  return (
    <>
      {variantes === null ? (
        <p className="vacio-ficha">Cargando…</p>
      ) : variantes.length === 0 ? (
        <p className="vacio-ficha">Sin variantes. Crea una por cada combinación que vendas (talla, color, calibre…): heredan precio, IVA, unidades y clase.</p>
      ) : (
        <table className="tabla-ficha" aria-label="Variantes">
          <thead>
            <tr><th>Código</th><th>Variante</th><th className="num">Venta</th><th className="num">Stock</th><th>Estado</th></tr>
          </thead>
          <tbody>
            {variantes.map((v) => (
              <tr key={v.id}>
                <td className="mono">{onAbrirArticulo ? <button type="button" className="enlace" onClick={() => onAbrirArticulo(v.id)}>{v.referencia}</button> : v.referencia}</td>
                <td>{v.variante}</td>
                <td className="num">{eurPrecio(v.precioUnitario)}</td>
                <td className="num">{v.controlarStock ? cantidad(v.stock) : "—"}</td>
                <td>{v.activo ? "" : <span className="pill err">De baja</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {puedeEditar && articulo.activo && (
        <>
          <h3 className="seccion-ficha">Nueva variante</h3>
          <table className="tabla-ficha tabla-atributos" aria-label="Atributos de la nueva variante">
            <thead>
              <tr><th>Atributo (talla, color, calibre…)</th><th>Valor</th></tr>
            </thead>
            <tbody>
              {atributos.map((a, i) => (
                <tr key={a.clave}>
                  <td>
                    <input aria-label={`Atributo ${i + 1}`} maxLength={60} value={a.nombre}
                      onChange={(e) => setAtributos(atributos.map((x) => (x.clave === a.clave ? { ...x, nombre: e.target.value } : x)))} />
                  </td>
                  <td>
                    <input aria-label={`Valor del atributo ${i + 1}`} maxLength={80} value={a.valor}
                      onChange={(e) => setAtributos(atributos.map((x) => (x.clave === a.clave ? { ...x, valor: e.target.value } : x)))} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="rejilla">
            <Campo etiqueta="Código de la variante" id="ar_var_codigo">
              <input id="ar_var_codigo" className="mono" maxLength={40} value={codigo} onChange={(e) => setCodigo(e.target.value)} />
            </Campo>
            <p className="nota-campo nota-lado">Sin código, toma el del artículo con un número: {articulo.referencia}-0001, {articulo.referencia}-0002…</p>
          </div>
          {error && <p className="ayuda-error" role="alert">{error}</p>}
          <div className="pie-lista">
            <button type="button" className="btn small ghost" onClick={() => setAtributos([...atributos, { clave: nuevaClave(), nombre: "", valor: "" }])}>+ Otro atributo</button>
            <button type="button" className="btn small secondary" disabled={ocupado} onClick={crear}>{ocupado ? "Creando…" : "Crear variante"}</button>
          </div>
        </>
      )}
    </>
  );
}
