import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { ApiError } from "../lib/api";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import { faltaObligatorio, PestanaCamposPersonalizados, useCamposPersonalizados, useObligatoriosEstandar } from "../components/CamposPersonalizados";
import { CuentasContables } from "../components/CuentasContables";
import { SelectorIva } from "../components/SelectorIva";
import { MercanciaFamilia } from "../components/CampoMercancia";
import { codigoConEspacios } from "../lib/mercancias";
import { nombreDePais } from "../lib/paises";
import { SelectorPais } from "../components/IdentidadFiscal";
import { ArticulosFamilia } from "../components/ArticulosFamilia";
import { UbicacionesDefecto } from "../components/UbicacionesDefecto";
import { useUbicacionesDefecto } from "../lib/ubicacionesDefecto";
import { CaracteristicasFamilia } from "../components/CaracteristicasFamilia";
import { CLASES_ARTICULO, nombreClase, SALIDAS_LOTE, SEGUIMIENTOS, type ClaseArticulo, type OrdenSalidaLote, type SeguimientoArticulo } from "../lib/articulos";
import { useCuentasContables } from "../lib/cuentasContables";
import {
  conSubfamilias, cuerpoFamilia, ErrorFamilia, formularioFamiliaDe, formularioFamiliaVacio, pestanaFamilia, quienFija, siguienteCodigoFamilia,
  type Familia, type FormularioFamilia, type SiNo,
} from "../lib/familias";
import { impuestosDeCompra, impuestosDeVenta, useImpuestos } from "../lib/impuestos";
import type { Opcion } from "../lib/tipos";
import { useUnidades } from "../lib/unidades";

interface Props {
  /** La familia a editar; null para darla de alta. */
  familia: Familia | null;
  /** Alta de una subfamilia: de quién cuelga. */
  padreId?: string;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la familia como quedó y el mensaje para el usuario. */
  onGuardado: (familia: Familia | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (baja, artículos): hay que refrescar la lista. */
  onCambio: () => void;
  /** Abre otra familia o el alta de una subfamilia; sin ellos, se enseñan sin enlace. */
  onAbrirFamilia?: (familia: Familia) => void;
  onNuevaSubfamilia?: (padreId: string) => void;
  onAbrirArticulo?: (id: string) => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => (Array.isArray(r) ? r : [])).catch(() => [] as T[]);
type Dialogo = "baja" | "reactivar" | "eliminar" | { enUso: string } | null;

/**
 * Ficha de una familia de artículos: de quién cuelga, lo que reciben sus artículos nuevos (y de quién lo hereda si no lo
 * fija ella), dónde se guardan, su IVA, las características que llevan, sus cuentas contables en la empresa y los artículos que tiene, con su margen frente al objetivo.
 */
export function FichaFamilia({ familia, padreId, onCerrar, onGuardado, onCambio, onAbrirFamilia, onNuevaSubfamilia, onAbrirArticulo, pestana }: Props) {
  const [editando, setEditando] = useState<Familia | null>(familia);
  const [form, setForm] = useState<FormularioFamilia>(() => (familia ? formularioFamiliaDe(familia) : formularioFamiliaVacio(padreId)));
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [proveedores, setProveedores] = useState<Opcion[]>([]);
  const [dialogo, setDialogo] = useState<Dialogo>(null);
  const [conLasSuyas, setConLasSuyas] = useState(true);
  const { impuestos, general } = useImpuestos();
  const unidades = useUnidades() ?? [];
  const puedeEditar = sesion.tienePermiso("producto.gestionar");

  const cargarFamilias = useCallback(() => {
    lista<Familia>("/familias").then(setFamilias);
  }, []);
  useEffect(cargarFamilias, [cargarFamilias]);
  useEffect(() => {
    lista<Opcion>("/proveedores?incluirInactivos=true").then(setProveedores);
  }, []);

  const id = editando?.id;
  const padre = familias.find((f) => f.id === form.padreId);
  const contables = useCuentasContables({ recurso: "familias", id, familia: padre, familiaGuardada: editando?.padreId });
  const guardadoEn = useUbicacionesDefecto({ recurso: "familias", id, familiaId: form.padreId, familiaGuardada: editando?.padreId });
  const adicionales = useCamposPersonalizados("familia", id);
  const obligatorios = useObligatoriosEstandar("familia");

  const set = <K extends keyof FormularioFamilia>(campo: K, valor: FormularioFamilia[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  const suyas = useMemo(() => (id ? conSubfamilias(id, familias) : new Set<string>()), [id, familias]);
  const hijas = familias.filter((f) => f.padreId === id && !!id);
  const inactivasDebajo = familias.filter((f) => f.id !== id && suyas.has(f.id) && !f.activo).length;
  const activasDebajo = familias.filter((f) => f.id !== id && suyas.has(f.id) && f.activo).length;
  const siguienteCodigo = editando ? "" : siguienteCodigoFamilia(familias);

  // Ni ella ni las que cuelgan de ella pueden ser su familia de arriba.
  const opcionesPadre: Opcion[] = useMemo(
    () => familias.filter((f) => !suyas.has(f.id)).map((f) => ({ id: f.id, nombre: f.rutaCompleta, activo: f.activo })),
    [familias, suyas],
  );

  /** Lo que se hereda en un campo vacío, para la opción sin elegir de su desplegable: «El de Fruta (kg)». */
  function heredado(campo: keyof Familia, texto: (f: Familia) => string, inicio: "El de" | "La de" | "Como" = "El de", nadie = "Sin indicar") {
    const f = quienFija(form.padreId, familias, campo);
    return f ? `${inicio} ${f.nombre} (${texto(f)})` : nadie;
  }
  /** Lo mismo bajo un campo de texto. */
  function notaHeredado(campo: keyof Familia, valor: string, texto: (f: Familia) => string): ReactNode {
    const f = valor.trim() ? undefined : quienFija(form.padreId, familias, campo);
    return f && <p className="nota-campo nota-heredada">Hereda {texto(f)} de {f.nombre}</p>;
  }
  const siONo = (v: boolean | null) => (v ? "sí" : "no");
  const claseEfectiva = form.clase || quienFija(form.padreId, familias, "clase")?.clase || undefined;
  const servicio = claseEfectiva === "Servicio";
  const seguimientoEfectivo = form.seguimiento || quienFija(form.padreId, familias, "seguimiento")?.seguimiento;
  const sinStock = form.controlarStock === "no" || (!form.controlarStock && quienFija(form.padreId, familias, "controlarStock")?.controlarStock === false);
  const conLotes = !servicio && !sinStock && (seguimientoEfectivo === "Lote" || seguimientoEfectivo === "Serie");

  async function guardar() {
    let datos: ReturnType<typeof cuerpoFamilia>;
    try {
      datos = cuerpoFamilia(form);
    } catch (e) {
      if (e instanceof ErrorFamilia) throw new ErrorFicha(e.message, e.pestana);
      throw e;
    }
    const falta = faltaObligatorio(
      obligatorios,
      { codigo: form.codigo || editando?.codigo || siguienteCodigo, iva_defecto: form.codigoIvaDefecto, proveedor: form.proveedorHabitualId, margen: form.margenObjetivo, prefijo: form.prefijoArticulos },
      { codigo: "datos", iva_defecto: "fiscal", proveedor: "articulos-nuevos", margen: "articulos-nuevos", prefijo: "articulos-nuevos" },
    );
    if (falta) throw new ErrorFicha(falta.mensaje, falta.pestana);
    const falloCuentas = contables.revisar();
    if (falloCuentas) throw new ErrorFicha(falloCuentas, "contabilidad");
    const falloUbicaciones = guardadoEn.revisar();
    if (falloUbicaciones) throw new ErrorFicha(falloUbicaciones, "almacen");
    const falloAdicionales = adicionales.revisar();
    if (falloAdicionales) throw new ErrorFicha(falloAdicionales.mensaje, falloAdicionales.pestana);

    let guardada: Familia | undefined;
    try {
      guardada = editando ? await api.put<Familia>(`/familias/${editando.id}`, datos) : await api.post<Familia>("/familias", datos);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaFamilia(mensaje));
    }

    // Las cuentas, las ubicaciones y los datos adicionales van aparte: si fallan, la familia queda guardada y la ficha abierta para corregirlo.
    const idGuardada = guardada?.id ?? editando?.id;
    const pasos: [() => Promise<unknown>, string, string][] = idGuardada
      ? [
          [() => contables.guardar(idGuardada), "contabilidad", "sus cuentas contables"],
          [() => guardadoEn.guardar(idGuardada), "almacen", "dónde se guardan sus artículos"],
          [() => adicionales.guardar(idGuardada), "adicionales", "sus datos adicionales"],
        ]
      : [];
    for (const [paso, pestanaPaso, que] of pasos) {
      try {
        await paso();
      } catch (e) {
        const mensaje = e instanceof Error ? e.message : `No se pudieron guardar ${que}.`;
        if (!editando && guardada) {
          setEditando(guardada);
          setForm(formularioFamiliaDe(guardada));
          cargarFamilias();
        }
        onCambio();
        throw new ErrorFicha(editando ? mensaje : `Familia dada de alta, pero falta guardar ${que}: ${mensaje}`, pestanaPaso);
      }
    }
    onGuardado(guardada ?? editando ?? undefined, editando ? "Familia guardada." : `Familia ${guardada?.codigo ?? ""} dada de alta.`.replace("  ", " "));
  }

  /** Baja o alta: queda hecho al momento, con la ficha abierta. */
  async function cambiarEstado(activo: boolean) {
    if (!editando) return;
    await api.post(`/familias/${editando.id}/${activo ? `reactivar${conLasSuyas && inactivasDebajo > 0 ? "?subfamilias=true" : ""}` : "baja"}`);
    const fresca = await api.get<Familia>(`/familias/${editando.id}`).catch(() => null);
    setEditando(fresca?.id === editando.id ? fresca : { ...editando, activo });
    setDialogo(null);
    cargarFamilias();
    onCambio();
  }

  async function eliminar() {
    if (!editando) return;
    try {
      await api.del(`/familias/${editando.id}`);
    } catch (e) {
      if (e instanceof ApiError && e.codigo?.endsWith(".en_uso")) {
        setDialogo({ enUso: e.message });
        return;
      }
      throw e;
    }
    setDialogo(null);
    onGuardado(undefined, "Familia eliminada.");
  }

  const subtitulo = editando ? (
    <>
      <span className="mono">Familia {editando.codigo}</span>
      {editando.nivel > 0 && <span>· {editando.rutaCompleta}</span>}
      <span>· {editando.articulos === 1 ? "1 artículo" : `${editando.articulos} artículos`}</span>
      {!editando.activo && <span className="pill err">De baja</span>}
    </>
  ) : (
    <span className="mono">Código {form.codigo.trim() || siguienteCodigo}</span>
  );

  const acciones = editando && puedeEditar ? (
    <>
      {editando.activo ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("reactivar")}>Reactivar</button>
      )}
      <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>
    </>
  ) : undefined;

  const selectorSiNo = (campo: "seVende" | "seCompra" | "controlarStock", etiqueta: string) => (
    <Campo etiqueta={etiqueta} id={`fa_${campo}`}>
      <select id={`fa_${campo}`} value={form[campo]} onChange={(e) => set(campo, e.target.value as SiNo)}>
        <option value="">{heredado(campo, (f) => siONo(f[campo]), "Como")}</option>
        <option value="si">Sí</option>
        <option value="no">No</option>
      </select>
    </Campo>
  );

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código" id="fa_codigo" ancho={2}>
            <input id="fa_codigo" className="mono" maxLength={20} value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Nombre" id="fa_nombre" ancho={4} obligatorio>
            <input id="fa_nombre" maxLength={80} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="Cuelga de" id="fa_padre" ancho={6}>
            <SelectorMaestro id="fa_padre" valor={form.padreId} opciones={opcionesPadre} onCambio={(v) => set("padreId", v)} vacioTexto="Ninguna: es una familia principal" />
          </Campo>
          {editando && form.nombre.trim() !== "" && form.nombre.trim() !== editando.nombre && (
            <p className="nota-campo nota-fila" role="note">
              Al guardar cambia también en sus artículos y en las reglas de contabilización de todas las empresas.
            </p>
          )}
          <Campo etiqueta="Observaciones internas" id="fa_obs" ancho={6}>
            <textarea id="fa_obs" rows={3} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && (
            <>
              <h3 className="seccion-ficha">Subfamilias</h3>
              <div className="nota-fila">
                {hijas.length === 0 ? <p className="vacio-ficha">No tiene.</p> : (
                  <table className="tabla-ficha" aria-label="Subfamilias">
                    <thead><tr><th>Código</th><th>Subfamilia</th><th className="num">Artículos</th></tr></thead>
                    <tbody>
                      {hijas.map((h) => (
                        <tr key={h.id}>
                          <td className="mono" data-titulo="Código">{h.codigo}</td>
                          <td data-titulo="Subfamilia">
                            {onAbrirFamilia ? <button type="button" className="enlace" onClick={() => onAbrirFamilia(h)}>{h.nombre}</button> : h.nombre}
                            {!h.activo && <span className="pill err">De baja</span>}
                          </td>
                          <td className="num" data-titulo="Artículos">{h.articulos || "—"}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
                {puedeEditar && onNuevaSubfamilia && editando.activo && (
                  <button type="button" className="btn small secondary" style={{ marginTop: 10 }} onClick={() => onNuevaSubfamilia(editando.id)}>+ Nueva subfamilia</button>
                )}
              </div>
              <SeccionRegistro tercero={editando} prefijo="fa" />
            </>
          )}
        </div>
      ),
    },
    {
      id: "articulos-nuevos",
      titulo: "Artículos nuevos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Prefijo del código" id="fa_prefijo">
            <input id="fa_prefijo" className="mono" maxLength={20} value={form.prefijoArticulos} onChange={(e) => set("prefijoArticulos", e.target.value)} />
            {notaHeredado("prefijoArticulos", form.prefijoArticulos, (f) => f.prefijoArticulos ?? "")}
          </Campo>
          <Campo etiqueta="Clase" id="fa_clase">
            <select id="fa_clase" value={form.clase} onChange={(e) => set("clase", e.target.value as ClaseArticulo | "")}>
              <option value="">{heredado("clase", (f) => (f.clase ? nombreClase(f.clase) : ""), "La de")}</option>
              {CLASES_ARTICULO.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Unidad" id="fa_unidad">
            <select id="fa_unidad" value={form.unidad} onChange={(e) => set("unidad", e.target.value)}>
              <option value="">{heredado("unidad", (f) => f.unidad ?? "", "La de", "La de los ajustes de la empresa")}</option>
              {unidades.filter((u) => u.activa || u.codigo === form.unidad).map((u) => <option key={u.id} value={u.codigo}>{u.codigo} · {u.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Proveedor habitual" id="fa_proveedor" ancho={4}>
            <SelectorMaestro id="fa_proveedor" valor={form.proveedorHabitualId} opciones={proveedores} onCambio={(v) => set("proveedorHabitualId", v)}
              vacioTexto={heredado("proveedorHabitualId", (f) => proveedores.find((p) => p.id === f.proveedorHabitualId)?.nombre ?? "…")} />
          </Campo>
          <Campo etiqueta="Margen objetivo sobre la venta (%)" id="fa_margen">
            <input id="fa_margen" className="num" inputMode="decimal" value={form.margenObjetivo} onChange={(e) => set("margenObjetivo", e.target.value)} />
            {notaHeredado("margenObjetivo", form.margenObjetivo, (f) => `${f.margenObjetivo?.toLocaleString("es-ES")} %`)}
          </Campo>
          <Campo etiqueta="Comisión del comercial (%)" id="fa_comision">
            <input id="fa_comision" className="num" inputMode="decimal" value={form.comisionVenta} onChange={(e) => set("comisionVenta", e.target.value)} />
            {notaHeredado("comisionVenta", form.comisionVenta, (f) => `${f.comisionVenta?.toLocaleString("es-ES")} %`)}
            {!form.comisionVenta.trim() && !quienFija(form.padreId, familias, "comisionVenta") && <p className="nota-campo">Vacía, la de cada comercial.</p>}
          </Campo>
          {selectorSiNo("seVende", "Se venden")}
          {selectorSiNo("seCompra", "Se compran")}
          {!servicio && (
            <>
              <h3 className="seccion-ficha">Almacén</h3>
              {selectorSiNo("controlarStock", "Controlar stock")}
              {!sinStock && (
                <Campo etiqueta="Trazabilidad" id="fa_seguimiento">
                  <select id="fa_seguimiento" value={form.seguimiento} onChange={(e) => set("seguimiento", e.target.value as SeguimientoArticulo | "")}>
                    <option value="">{heredado("seguimiento", (f) => SEGUIMIENTOS.find((s) => s.valor === f.seguimiento)?.nombre.toLowerCase() ?? "", "La de")}</option>
                    {SEGUIMIENTOS.map((s) => <option key={s.valor} value={s.valor}>{s.nombre}</option>)}
                  </select>
                </Campo>
              )}
              {conLotes && (
                <>
                  <Campo etiqueta="Vida útil (días)" id="fa_vida">
                    <input id="fa_vida" className="num" inputMode="numeric" value={form.vidaUtilDias} onChange={(e) => set("vidaUtilDias", e.target.value)} />
                    {notaHeredado("vidaUtilDias", form.vidaUtilDias, (f) => `${f.vidaUtilDias} días`)}
                  </Campo>
                  <Campo etiqueta="Días mínimos al servir" id="fa_minvida">
                    <input id="fa_minvida" className="num" inputMode="numeric" value={form.diasMinimosVida} onChange={(e) => set("diasMinimosVida", e.target.value)} />
                    {notaHeredado("diasMinimosVida", form.diasMinimosVida, (f) => `${f.diasMinimosVida} días`)}
                  </Campo>
                  <Campo etiqueta="Sale primero" id="fa_salida">
                    <select id="fa_salida" value={form.salidaLotes} onChange={(e) => set("salidaLotes", e.target.value as OrdenSalidaLote | "")}>
                      <option value="">{heredado("salidaLotes", (f) => SALIDAS_LOTE.find((s) => s.valor === f.salidaLotes)?.nombre.toLowerCase() ?? "", "Como")}</option>
                      {SALIDAS_LOTE.map((s) => <option key={s.valor} value={s.valor}>{s.nombre}</option>)}
                    </select>
                  </Campo>
                </>
              )}
              <h3 className="seccion-ficha">Comercio exterior</h3>
              <Campo etiqueta="País de origen" id="fa_pais">
                <SelectorPais id="fa_pais" sinPais valor={form.paisOrigen} onCambio={(v) => set("paisOrigen", v)} />
                {notaHeredado("paisOrigen", form.paisOrigen, (f) => nombreDePais(f.paisOrigen))}
              </Campo>
              <MercanciaFamilia valor={form.codigoIntrastat} onCambio={(v) => set("codigoIntrastat", v)}>
                {notaHeredado("codigoIntrastat", form.codigoIntrastat, (f) => codigoConEspacios(f.codigoIntrastat))}
              </MercanciaFamilia>
            </>
          )}
          {!!editando?.articulos && (
            <p className="nota-campo nota-fila" style={{ marginTop: 10 }}>El margen objetivo y la comisión valen para todos sus artículos. Lo demás no cambia en los que ya tiene: para eso está «Poner los valores de la familia», en la pestaña Artículos.</p>
          )}
        </div>
      ),
    },
    ...(servicio || !guardadoEn.ve
      ? []
      : [{
          id: "almacen",
          titulo: "Almacén",
          contenido: <UbicacionesDefecto estado={guardadoEn} proveedores={proveedores} nombreFamilia={(f) => familias.find((x) => x.id === f)?.nombre ?? ""} />,
        }]),
    {
      id: "fiscal",
      titulo: "Fiscal",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="IVA de venta" id="fa_iva" ancho={3}>
            <SelectorIva id="fa_iva" valor={form.codigoIvaDefecto} opciones={impuestosDeVenta(impuestos)}
              vacio={heredado("codigoIvaDefecto", (f) => f.codigoIvaDefecto ?? "", "El de", `El general de la empresa (${general})`)} onCambio={(v) => set("codigoIvaDefecto", v)} />
          </Campo>
          <Campo etiqueta="IVA de compra" id="fa_ivac" ancho={3}>
            <SelectorIva id="fa_ivac" valor={form.codigoIvaCompraDefecto} opciones={impuestosDeCompra(impuestos)}
              vacio={heredado("codigoIvaCompraDefecto", (f) => f.codigoIvaCompraDefecto ?? "", "El de", "El mismo que el de venta")} onCambio={(v) => set("codigoIvaCompraDefecto", v)} />
          </Campo>
        </div>
      ),
    },
    {
      id: "caracteristicas",
      titulo: "Características",
      contenido: (
        <CaracteristicasFamilia padreId={form.padreId} familias={familias} propias={form.caracteristicas} onPropias={(l) => set("caracteristicas", l)} puedeEditar={puedeEditar} />
      ),
    },
    { id: "contabilidad", titulo: "Contabilidad", contenido: <CuentasContables estado={contables} clase={claseEfectiva} /> },
    ...(editando
      ? [{
          id: "articulos",
          titulo: `Artículos${editando.articulos ? ` (${editando.articulos})` : ""}`,
          contenido: (
            <ArticulosFamilia familia={editando} familias={familias} proveedores={proveedores} puedeEditar={puedeEditar} onAbrirArticulo={onAbrirArticulo}
              onCambio={() => {
                cargarFamilias();
                api.get<Familia>(`/familias/${editando.id}`).then((f) => f && setEditando(f)).catch(() => undefined);
                onCambio();
              }} />
          ),
        }]
      : []),
    ...(adicionales.campos.length > 0
      ? [{ id: "adicionales", titulo: "Datos adicionales", contenido: <PestanaCamposPersonalizados estado={adicionales} prefijo="fa" /> }]
      : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : form.padreId ? "Nueva subfamilia" : "Nueva familia"} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar}
        acciones={acciones} soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "baja" && editando && (
        <Confirmacion titulo={`Dar de baja «${editando.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
          No se ofrecerá a los artículos nuevos y los que la tienen la conservan.
          {activasDebajo > 0 && ` ${activasDebajo === 1 ? "La subfamilia que cuelga de ella se da" : `Las ${activasDebajo} subfamilias que cuelgan de ella se dan`} también de baja.`}
        </Confirmacion>
      )}
      {dialogo === "reactivar" && editando && (
        <Confirmacion titulo={`Reactivar «${editando.nombre}»`} textoAceptar="Reactivar" onAceptar={() => cambiarEstado(true)} onCancelar={() => setDialogo(null)}>
          Vuelve a ofrecerse a los artículos nuevos.
          {inactivasDebajo > 0 && (
            <label className="casilla">
              <input type="checkbox" checked={conLasSuyas} onChange={(e) => setConLasSuyas(e.target.checked)} />
              Reactivar también {inactivasDebajo === 1 ? "la subfamilia de baja que cuelga de ella" : `las ${inactivasDebajo} subfamilias de baja que cuelgan de ella`}
            </label>
          )}
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
          Se borra con sus cuentas contables y sus ubicaciones por defecto en todas las empresas del grupo. Solo es posible si no tiene subfamilias, artículos, comisiones ni reglas de contabilización.
        </Confirmacion>
      )}
      {dialogo !== null && typeof dialogo === "object" && editando && (
        editando.activo ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
            {dialogo.enUso}
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} onCancelar={() => setDialogo(null)}>
            {dialogo.enUso.split(" Puedes darla de baja")[0]} Ya está de baja: no se ofrece a los artículos nuevos.
          </Confirmacion>
        )
      )}
    </>
  );
}
