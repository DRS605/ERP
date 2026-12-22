import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { cantidad, eurPrecio, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/cartasPorte";
import type { Familia } from "../lib/familias";
import { enDivisa } from "../lib/proveedoresArticulo";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import { DataTable, type Columna } from "../components/DataTable";
import { DialogoPrecios } from "../components/DialogoPrecios";
import {
  AMBITOS, cuerpoTarifa, formularioTarifaDe, formularioTarifaVacio, porUnidad, PROCESOS, sinAplicar, textoPrecio, vigencia,
  type CambioPrecio, type ClienteDeTarifa, type FormularioTarifa, type LineaPrecios, type Tarifa,
} from "../lib/tarifas";

interface Props {
  /** La tarifa a editar; null para darla de alta. */
  tarifa: Tarifa | null;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la tarifa como quedó y el mensaje para el usuario. */
  onGuardado: (tarifa: Tarifa | undefined, mensaje: string) => void;
  /** Recién dada de alta o copiada: se abre para poner sus precios. */
  onCreada: (tarifa: Tarifa, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (precios, baja): hay que refrescar la lista. */
  onCambio: () => void;
  onAbrirArticulo?: (id: string) => void;
  onAbrirCliente?: (id: string) => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/**
 * Ficha de una tarifa de venta: cuándo vale, en qué divisa y si lleva el IVA; los precios de sus artículos, de sus familias o
 * de todos; los clientes que la tienen y los cambios que ha habido. Los precios se guardan al aceptar cada uno.
 */
export function FichaTarifa({ tarifa, onCerrar, onGuardado, onCreada, onCambio, onAbrirArticulo, onAbrirCliente, pestana }: Props) {
  const [editando, setEditando] = useState<Tarifa | null>(tarifa);
  const [form, setForm] = useState<FormularioTarifa>(() => (tarifa ? formularioTarifaDe(tarifa) : formularioTarifaVacio()));
  const [divisas, setDivisas] = useState<{ codigo: string; nombre: string }[]>([]);
  const [lineas, setLineas] = useState<LineaPrecios[] | null>(null);
  const [errorLineas, setErrorLineas] = useState("");
  const [clientes, setClientes] = useState<ClienteDeTarifa[] | null>(null);
  const [errorClientes, setErrorClientes] = useState("");
  const [versiones, setVersiones] = useState(0);
  const [dialogo, setDialogo] = useState<"eliminar" | "baja" | "copiar" | null>(null);
  const [copia, setCopia] = useState({ nombre: "", codigo: "" });
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const empresa = sesion.empresa;

  const id = editando?.id;
  const cargarLineas = useCallback(() => {
    if (!id) return;
    api.get<LineaPrecios[]>(`/tarifas/${id}/precios`).then((l) => { setLineas(l ?? []); setErrorLineas(""); }).catch((e: Error) => setErrorLineas(e.message));
  }, [id]);
  useEffect(cargarLineas, [cargarLineas]);
  useEffect(() => {
    if (!id) return;
    api.get<ClienteDeTarifa[]>(`/tarifas/${id}/clientes`).then((l) => setClientes(l ?? [])).catch((e: Error) => setErrorClientes(e.message));
  }, [id]);
  useEffect(() => {
    api.get<{ codigo: string; nombre: string }[]>("/divisas").then((l) => setDivisas(Array.isArray(l) ? l : [])).catch(() => setDivisas([]));
  }, []);

  const set = <K extends keyof FormularioTarifa>(campo: K, valor: FormularioTarifa[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  function datos(activa: boolean) {
    try {
      // La que es solo de una empresa lo sigue siendo de la misma.
      return cuerpoTarifa(form, activa, editando?.empresaId ?? empresa?.id ?? null);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
  }

  async function guardar() {
    const cuerpo = datos(editando?.activa ?? true);
    try {
      if (editando) {
        const guardada = await api.put<Tarifa>(`/tarifas/${editando.id}`, cuerpo);
        onGuardado(guardada ?? editando, "Tarifa guardada.");
        return;
      }
      const creada = await api.post<Tarifa>("/tarifas", cuerpo);
      if (creada) onCreada(creada, `Tarifa «${creada.nombre}» dada de alta. Pon sus precios.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  /** Baja o alta, con los datos que ya estaban guardados: lo que se esté escribiendo no se guarda. */
  async function cambiarEstado(activa: boolean) {
    if (!editando) return;
    const quedo = await api.put<Tarifa>(`/tarifas/${editando.id}`, cuerpoTarifa(formularioTarifaDe(editando), activa, editando.empresaId));
    if (quedo) {
      setEditando(quedo);
      if (quedo.esDefecto !== editando.esDefecto) set("esDefecto", quedo.esDefecto);
    }
    setDialogo(null);
    onCambio();
  }

  async function copiar() {
    if (!editando) return;
    if (!copia.nombre.trim()) throw new Error("Escribe el nombre de la tarifa nueva.");
    const nueva = await api.post<Tarifa>(`/tarifas/${editando.id}/copia`, { nombre: copia.nombre.trim(), codigo: copia.codigo.trim() || null });
    setDialogo(null);
    if (nueva) onCreada(nueva, `Tarifa «${nueva.nombre}» creada con los precios de «${editando.nombre}».`);
  }

  async function eliminar() {
    if (!editando) return;
    await api.del(`/tarifas/${editando.id}`);
    setDialogo(null);
    onGuardado(undefined, `Tarifa «${editando.nombre}» eliminada.`);
  }

  const conPrecios = (lineas?.length ?? editando?.numeroLineas ?? 0) > 0;
  const cambiaSentido = editando && conPrecios && (form.divisa !== editando.divisa || form.preciosConIva !== editando.preciosConIva);
  const motivo = editando ? sinAplicar(editando) : "";
  const cuantos = (n: number | undefined) => (n ? ` (${n})` : "");

  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">{editando.codigo}</span>}
      <span>{editando.codigo && "· "}{editando.divisa}, {editando.preciosConIva ? "con IVA" : "sin IVA"}</span>
      {vigencia(editando) && <span>· {vigencia(editando)}</span>}
      {editando.esDefecto && <span className="pill ok">Por defecto</span>}
      {motivo && <span className={`pill ${editando.activa ? "warn" : "err"}`}>{motivo}</span>}
    </>
  ) : undefined;

  const acciones = editando && puedeEditar ? (
    <>
      <button type="button" className="btn small terciario" onClick={() => { setCopia({ nombre: "", codigo: "" }); setDialogo("copiar"); }}>Copiar en otra</button>
      {editando.activa ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void cambiarEstado(true)}>Reactivar</button>
      )}
      <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>
    </>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código" id="tv_codigo" ancho={1}>
            <input id="tv_codigo" className="mono" maxLength={20} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Nombre" id="tv_nombre" ancho={3} obligatorio>
            <input id="tv_nombre" maxLength={120} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="La usan" id="tv_empresa" ancho={2}>
            <select id="tv_empresa" value={form.soloEstaEmpresa ? "una" : "todas"} onChange={(e) => set("soloEstaEmpresa", e.target.value === "una")}>
              <option value="todas">Todas las empresas del grupo</option>
              <option value="una">Solo {empresa?.razonSocial ?? "esta empresa"}</option>
            </select>
          </Campo>
          <Campo etiqueta="Descripción" id="tv_descripcion" ancho={6}>
            <input id="tv_descripcion" maxLength={400} value={form.descripcion} onChange={(e) => set("descripcion", e.target.value)} />
          </Campo>
          <h3 className="seccion-ficha">Cuándo se aplica</h3>
          <Campo etiqueta="Desde" id="tv_desde" ancho={2}>
            <input id="tv_desde" type="date" value={form.fechaInicio} onChange={(e) => set("fechaInicio", e.target.value)} />
          </Campo>
          <Campo etiqueta="Hasta" id="tv_hasta" ancho={2}>
            <input id="tv_hasta" type="date" value={form.fechaFin} onChange={(e) => set("fechaFin", e.target.value)} />
          </Campo>
          <div className="campo ancho-6 campo-casilla">
            <label className="casilla" htmlFor="tv_defecto">
              <input id="tv_defecto" type="checkbox" checked={form.esDefecto} onChange={(e) => set("esDefecto", e.target.checked)} />
              Tarifa por defecto: se aplica a los clientes que no tienen otra
            </label>
          </div>
          <h3 className="seccion-ficha">Sus precios</h3>
          <Campo etiqueta="Divisa" id="tv_divisa" ancho={2}>
            <select id="tv_divisa" value={form.divisa} onChange={(e) => set("divisa", e.target.value)}>
              {!divisas.some((d) => d.codigo === form.divisa) && <option>{form.divisa}</option>}
              {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="IVA" id="tv_iva" ancho={2}>
            <select id="tv_iva" value={form.preciosConIva ? "con" : "sin"} onChange={(e) => set("preciosConIva", e.target.value === "con")}>
              <option value="sin">Precios sin IVA</option>
              <option value="con">Precios con IVA incluido</option>
            </select>
          </Campo>
          <div className="campo ancho-6 campo-casilla">
            <label className="casilla" htmlFor="tv_permite">
              <input id="tv_permite" type="checkbox" checked={form.permiteCambiarPrecio} onChange={(e) => set("permiteCambiarPrecio", e.target.checked)} />
              Se puede cambiar el precio en el documento
            </label>
          </div>
          {cambiaSentido && (
            <p className="nota-campo nota-fila" role="note">
              Los precios que ya tiene no se convierten: siguen siendo los mismos números, ahora en {form.divisa} y {form.preciosConIva ? "con IVA" : "sin IVA"}.
            </p>
          )}
          {editando && <SeccionRegistro tercero={{ ...editando, activo: editando.activa }} prefijo="tv" />}
        </div>
      ),
    },
    ...(editando
      ? [
          {
            id: "precios", titulo: `Precios${cuantos(lineas?.length ?? editando.numeroLineas)}`,
            contenido: (
              <PestanaPrecios tarifa={editando} lineas={lineas} error={errorLineas} puedeEditar={puedeEditar} onAbrirArticulo={onAbrirArticulo}
                onGuardado={() => { cargarLineas(); setVersiones((v) => v + 1); onCambio(); }} />
            ),
          },
          { id: "clientes", titulo: `Clientes${cuantos(clientes?.length)}`, contenido: <PestanaClientes clientes={clientes} error={errorClientes} porDefecto={editando.esDefecto} onAbrir={onAbrirCliente} /> },
          { id: "historico", titulo: "Histórico", contenido: <PestanaHistorico key={versiones} tarifa={editando} /> },
        ]
      : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : "Nueva tarifa de venta"} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar}
        acciones={acciones} soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "copiar" && editando && (
        <Confirmacion titulo={`Copiar «${editando.nombre}» en otra tarifa`} textoAceptar="Copiar" onAceptar={copiar} onCancelar={() => setDialogo(null)}>
          <span className="campo">
            <label htmlFor="tv_copia_nombre">Nombre de la nueva</label>
            <input id="tv_copia_nombre" maxLength={120} value={copia.nombre} onChange={(e) => setCopia((c) => ({ ...c, nombre: e.target.value }))} />
          </span>
          <span className="campo">
            <label htmlFor="tv_copia_codigo">Código</label>
            <input id="tv_copia_codigo" className="mono" maxLength={20} value={copia.codigo} onChange={(e) => setCopia((c) => ({ ...c, codigo: e.target.value }))} />
          </span>
          Lleva los mismos datos y los precios que aún valen. Los clientes se quedan en la que tienen.
        </Confirmacion>
      )}
      {dialogo === "baja" && editando && (
        <Confirmacion titulo={`Dar de baja «${editando.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
          Deja de aplicarse desde ahora. {clientes?.length ? `Sus ${clientes.length === 1 ? "cliente pasa" : `${clientes.length} clientes pasan`} a la tarifa por defecto o al precio de la ficha. ` : ""}
          Los documentos hechos no cambian.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        clientes?.length ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} onCancelar={() => setDialogo(null)}>
            La {clientes.length === 1 ? "tiene 1 cliente" : `tienen ${clientes.length} clientes`}. Ponles otra o dala de baja para que no se aplique.
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
            Se eliminan también sus precios y su histórico.
          </Confirmacion>
        )
      )}
    </>
  );
}

const claseDe = (l: LineaPrecios) => (l.ambito === "Articulo" ? "" : l.ambito === "Familia" ? "Familia" : "Todos los artículos");

function PestanaPrecios({ tarifa, lineas, error, puedeEditar, onGuardado, onAbrirArticulo }: {
  tarifa: Tarifa;
  lineas: LineaPrecios[] | null;
  error: string;
  puedeEditar: boolean;
  onGuardado: () => void;
  onAbrirArticulo?: (id: string) => void;
}) {
  // undefined: cerrado; null: poner un precio nuevo.
  const [abierta, setAbierta] = useState<LineaPrecios | null | undefined>();
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [aviso, setAviso] = useState("");
  const [fallo, setFallo] = useState("");
  const hoy = hoyIso();
  useEffect(() => {
    if (puedeEditar) api.get<Familia[]>("/familias").then((f) => setFamilias(Array.isArray(f) ? f : [])).catch(() => setFamilias([]));
  }, [puedeEditar]);

  const columnas: Columna<LineaPrecios>[] = useMemo(() => {
    const vigentes = (l: LineaPrecios) => l.precios.filter((p) => p.vigente);
    const proximo = (l: LineaPrecios) => l.precios.filter((p) => p.desde && p.desde > hoy).map((p) => p.desde!).sort()[0];
    return [
      { clave: "codigo", titulo: "Código", valor: (l) => l.codigo ?? "", render: (l) => <span className="mono celda-precio">{l.codigo}</span> },
      {
        clave: "nombre", titulo: "Para", valor: (l) => (l.ambito === "Todos" ? "Todos los artículos" : l.nombre),
        render: (l) => (
          <>
            {l.ambito === "Todos" ? <strong>Todos los artículos</strong> : l.nombre}
            {l.ambito === "Familia" && <span className="pill info marca-baja">Familia</span>}
            {!l.activo && <span className="pill err marca-baja">De baja</span>}
          </>
        ),
      },
      { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (l) => l.familia ?? claseDe(l), render: (l) => l.familia ?? "" },
      {
        clave: "precio", titulo: "Precio", sinOrden: true, filtro: false, valor: (l) => vigentes(l).map((p) => textoPrecio(p, tarifa.divisa)).join(" / "),
        render: (l) => {
          const v = vigentes(l);
          const siguiente = proximo(l);
          return (
            <div className="celda-precio">
              {v.length > 0 ? textoPrecio(v[0], tarifa.divisa) : "Hoy no tiene"}
              {v.length > 1 && <span className="dato-menor">{v.length} precios por cantidad</span>}
              {v[0]?.hasta && <span className="dato-menor">Oferta hasta el {fecha(v[0].hasta)}</span>}
              {siguiente && <span className="dato-menor">Cambia el {fecha(siguiente)}</span>}
            </div>
          );
        },
      },
      { clave: "por", titulo: "Por", filtro: "opciones", valor: (l) => (l.ambito === "Articulo" ? porUnidad(l.unidad, l.precioPor) : ""), render: (l) => (l.ambito === "Articulo" ? porUnidad(l.unidad, l.precioPor) : "") },
      { clave: "neto", titulo: "Queda", numerica: true, valor: (l) => l.hoy?.neto ?? null, render: (l) => (l.hoy ? enDivisa(l.hoy.neto, tarifa.divisa) : "") },
      {
        clave: "siniva", titulo: "Sin IVA la unidad base", numerica: true, valor: (l) => l.hoy?.sinIva ?? null,
        render: (l) => (l.hoy?.sinIva != null ? <>{eurPrecio(l.hoy.sinIva)}{l.unidadBase && <span className="dato-menor">por {l.unidadBase}</span>}</> : ""),
      },
      { clave: "ficha", titulo: "En su ficha", numerica: true, valor: (l) => l.precioFicha, render: (l) => (l.precioFicha !== null ? eurPrecio(l.precioFicha) : "") },
      {
        clave: "margen", titulo: "Margen %", numerica: true, valor: (l) => l.hoy?.margen ?? null,
        render: (l) => (l.hoy?.margen != null ? <span className={l.hoy.margen < 0 ? "neg" : undefined}>{l.hoy.margen.toLocaleString("es-ES")} %</span> : ""),
      },
    ];
  }, [tarifa.divisa, hoy]);

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!lineas) return <p className="vacio-ficha">Cargando…</p>;

  return (
    <>
      {puedeEditar && (
        <div className="acciones-lista acciones-pestana">
          <button type="button" className="btn small" onClick={() => { setAviso(""); setAbierta(null); }}>+ Poner precio</button>
        </div>
      )}
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      {fallo && <p className="ayuda-error" role="alert">{fallo}</p>}
      <DataTable columnas={columnas} filas={lineas} nombres={["precio", "precios"]} exportarComo={`tarifa-${tarifa.codigo ?? tarifa.nombre}`} claveFila={(l) => l.id} onFila={(l) => { setAviso(""); setAbierta(l); }}
        vacio="No tiene precios: se vende al de la ficha de cada artículo." />
      <p className="nota-campo" style={{ marginTop: 10 }}>Primero vale el precio del artículo; si no tiene, el de su familia, y si no, el de todos.</p>
      {abierta !== undefined && (
        <DialogoPrecios titulo={abierta ? (abierta.ambito === "Todos" ? "Todos los artículos" : abierta.nombre) : "Poner precio"} tarifa={tarifa} linea={abierta} familias={familias} soloLectura={!puedeEditar}
          onCerrar={() => setAbierta(undefined)}
          onAbrirArticulo={abierta?.productoId && onAbrirArticulo ? () => onAbrirArticulo(abierta.productoId!) : undefined}
          onGuardar={async (datos) => {
            const quedo = await api.put<LineaPrecios>(`/tarifas/${tarifa.id}/precios`, datos);
            setAbierta(undefined);
            setAviso(quedo ? `Precio guardado: ${quedo.ambito === "Todos" ? "todos los artículos" : quedo.nombre}.` : "Precio guardado.");
            onGuardado();
          }}
          onQuitar={abierta ? () => {
            const quien = abierta.ambito === "Todos" ? "El precio de todos" : abierta.nombre;
            setAbierta(undefined);
            api.del(`/tarifas/precios/${abierta.id}`).then(() => { setFallo(""); setAviso(`${quien} ya no está en la tarifa.`); onGuardado(); }).catch((e: Error) => setFallo(e.message));
          } : undefined} />
      )}
    </>
  );
}

function PestanaClientes({ clientes, error, porDefecto, onAbrir }: { clientes: ClienteDeTarifa[] | null; error: string; porDefecto: boolean; onAbrir?: (id: string) => void }) {
  const columnas: Columna<ClienteDeTarifa>[] = [
    { clave: "codigo", titulo: "Código", valor: (c) => c.codigo ?? "", render: (c) => <span className="mono">{c.codigo}</span> },
    { clave: "nombre", titulo: "Cliente", valor: (c) => c.nombre, render: (c) => <>{c.nombre}{!c.activo && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "nif", titulo: "NIF", valor: (c) => c.nif ?? "", render: (c) => <span className="mono">{c.nif}</span> },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: (c) => c.tipo ?? "", render: (c) => c.tipo ?? "" },
    { clave: "poblacion", titulo: "Población", valor: (c) => c.poblacion ?? "", render: (c) => c.poblacion ?? "" },
  ];
  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!clientes) return <p className="vacio-ficha">Cargando…</p>;
  return (
    <>
      {porDefecto && <p className="nota-campo">Además de estos, se aplica a todos los que no tienen una tarifa en su ficha.</p>}
      <DataTable columnas={columnas} filas={clientes} nombres={["cliente", "clientes"]} exportarComo="clientes-tarifa" claveFila={(c) => c.id} onFila={onAbrir && ((c) => onAbrir(c.id))}
        vacio="Ningún cliente la tiene. Se asigna en la pestaña Comercial de su ficha." />
    </>
  );
}

const POR_PAGINA = 200;

function PestanaHistorico({ tarifa }: { tarifa: Tarifa }) {
  const [filtro, setFiltro] = useState({ desde: "", hasta: "" });
  const [limite, setLimite] = useState(POR_PAGINA);
  const [datos, setDatos] = useState<{ total: number; cambios: CambioPrecio[] } | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    const q = new URLSearchParams({ limite: String(limite) });
    if (filtro.desde) q.set("desde", filtro.desde);
    if (filtro.hasta) q.set("hasta", filtro.hasta);
    api.get<{ total: number; cambios: CambioPrecio[] }>(`/tarifas/${tarifa.id}/historico?${q}`)
      .then((h) => { if (vigente) { setDatos(h ?? { total: 0, cambios: [] }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [tarifa.id, filtro, limite]);

  const enPalabras = (p: CambioPrecio["anterior"]) => (p ? `${textoPrecio(p, tarifa.divisa)}${p.unidad && p.precio !== null ? ` por ${porUnidad(p.unidad, p.precioPor)}` : ""}` : "");
  const columnas: Columna<CambioPrecio>[] = [
    { clave: "cuando", titulo: "Cuándo", valor: (c) => c.registradoEn, render: (c) => fechaHora(c.registradoEn) },
    { clave: "usuario", titulo: "Quién", filtro: "opciones", valor: (c) => c.usuario ?? "", render: (c) => c.usuario ?? "" },
    { clave: "nombre", titulo: "Para", valor: (c) => (c.ambito === "Todos" ? "Todos los artículos" : c.nombre), render: (c) => <>{c.codigo && <span className="mono">{c.codigo} </span>}{c.ambito === "Todos" ? "Todos los artículos" : c.nombre}{c.ambito === "Familia" && <span className="dato-menor">{AMBITOS.Familia}</span>}</> },
    {
      clave: "vale", titulo: "Vale", filtro: false, valor: (c) => c.desde ?? "",
      render: (c) => <>{c.desde ? `Desde ${fecha(c.desde)}` : "Siempre"}{c.hasta && ` hasta ${fecha(c.hasta)}`}{c.cantidadDesde > 0 && <span className="dato-menor">A partir de {cantidad(c.cantidadDesde)}</span>}</>,
    },
    { clave: "antes", titulo: "Antes", filtro: false, valor: (c) => enPalabras(c.anterior), render: (c) => enPalabras(c.anterior) || "No lo había" },
    { clave: "ahora", titulo: "Ahora", filtro: false, valor: (c) => enPalabras(c.nuevo), render: (c) => enPalabras(c.nuevo) || "Quitado" },
    { clave: "proceso", titulo: "Cómo", filtro: "opciones", valor: (c) => PROCESOS[c.proceso], render: (c) => PROCESOS[c.proceso] },
  ];

  return (
    <>
      <div className="acciones-lista acciones-pestana">
        <label className="fecha-filtro">Desde <input type="date" value={filtro.desde} onChange={(e) => setFiltro((f) => ({ ...f, desde: e.target.value }))} /></label>
        <label className="fecha-filtro">Hasta <input type="date" value={filtro.hasta} onChange={(e) => setFiltro((f) => ({ ...f, hasta: e.target.value }))} /></label>
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && (
        <DataTable columnas={columnas} filas={datos.cambios} nombres={["cambio", "cambios"]} exportarComo={`historico-tarifa-${tarifa.codigo ?? tarifa.nombre}`}
          claveFila={(c) => `${c.registradoEn}|${c.ambito}|${c.codigo ?? c.nombre}|${c.desde ?? ""}|${c.cantidadDesde}`} vacio="No hay cambios de precio en esas fechas." />
      )}
      {datos && datos.total > datos.cambios.length && (
        <p className="nota-campo" style={{ marginTop: 10 }}>
          Se ven los {datos.cambios.length} últimos de {datos.total}. <button type="button" className="btn small secondary" onClick={() => setLimite((l) => l + POR_PAGINA)}>Ver más</button>
        </p>
      )}
    </>
  );
}
