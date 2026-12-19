import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

// Productos (catálogo). Engancha con Familias: filtra el listado por familia y, en el alta,
// el selector de familia hereda el IVA por defecto de la familia elegida. Comparte endpoints
// con la interfaz clásica (/productos, /productos/buscar, /familias, /impuestos).

type Tipo = "Bien" | "Servicio";

interface Producto {
  id: string;
  referencia: string | null;
  nombre: string;
  tipo: Tipo;
  precioUnitario: number;
  precioCompra: number;
  codigoIva: string;
  porcentajeIva: number;
  unidad: string;
  activo: boolean;
  controlarStock: boolean;
  stock: number;
  familia: string | null;
  familiaId: string | null;
}

interface Pagina {
  elementos: Producto[];
  total: number;
  pagina: number;
  tamanoPagina: number;
}

interface Familia {
  id: string;
  nombre: string;
  rutaCompleta: string;
  codigoIvaDefecto: string | null;
}

interface Impuesto {
  codigo: string;
  nombre: string;
  porcentaje: number;
}

interface Form {
  nombre: string;
  referencia: string;
  tipo: Tipo;
  familiaId: string;
  codigoIva: string;
  unidad: string;
  precioUnitario: string;
  precioCompra: string;
  controlarStock: boolean;
}
const vacio: Form = { nombre: "", referencia: "", tipo: "Bien", familiaId: "", codigoIva: "", unidad: "ud", precioUnitario: "", precioCompra: "", controlarStock: false };

export function Productos() {
  const toast = useToast();
  const [pagina, setPagina] = useState<Pagina | null>(null);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [impuestos, setImpuestos] = useState<Impuesto[]>([]);
  const [error, setError] = useState("");

  // Filtros del listado.
  const [texto, setTexto] = useState("");
  const [familiaFiltro, setFamiliaFiltro] = useState("");
  const [incluirInactivos, setIncluirInactivos] = useState(false);

  const [editando, setEditando] = useState<Producto | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const buscar = useCallback(() => {
    const p = new URLSearchParams();
    if (texto.trim()) p.set("texto", texto.trim());
    if (familiaFiltro) p.set("familiaId", familiaFiltro);
    if (incluirInactivos) p.set("incluirInactivos", "true");
    p.set("tamanoPagina", "200");
    api
      .get<Pagina>(`/productos/buscar?${p.toString()}`)
      .then(setPagina)
      .catch((e: Error) => setError(e.message));
  }, [texto, familiaFiltro, incluirInactivos]);

  // Rebusca al cambiar filtros, con un pequeño retardo para el texto.
  const primera = useRef(true);
  useEffect(() => {
    const t = setTimeout(buscar, primera.current ? 0 : 250);
    primera.current = false;
    return () => clearTimeout(t);
  }, [buscar]);

  useEffect(() => {
    api.get<Familia[]>("/familias").then(setFamilias).catch(() => setFamilias([]));
    api.get<Impuesto[]>("/impuestos").then(setImpuestos).catch(() => setImpuestos([]));
  }, []);

  function abrirNuevo() {
    setForm({ ...vacio, familiaId: familiaFiltro });
    setEditando(null);
    setAbierto(true);
  }

  function abrirEdicion(p: Producto) {
    setForm({
      nombre: p.nombre,
      referencia: p.referencia ?? "",
      tipo: p.tipo,
      familiaId: p.familiaId ?? "",
      codigoIva: p.codigoIva ?? "",
      unidad: p.unidad ?? "ud",
      precioUnitario: String(p.precioUnitario ?? ""),
      precioCompra: p.precioCompra ? String(p.precioCompra) : "",
      controlarStock: p.controlarStock,
    });
    setEditando(p);
    setAbierto(true);
  }

  // El enganche con Familias: al elegir familia, si tiene IVA por defecto y aún no se ha fijado
  // uno, se hereda. Así clasificar el artículo ya arrastra su fiscalidad.
  function elegirFamilia(familiaId: string) {
    const fam = familias.find((f) => f.id === familiaId);
    setForm((f) => ({
      ...f,
      familiaId,
      codigoIva: !f.codigoIva && fam?.codigoIvaDefecto ? fam.codigoIvaDefecto : f.codigoIva,
    }));
  }

  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      referencia: form.referencia.trim() || null,
      tipo: form.tipo,
      familiaId: form.familiaId || null,
      codigoIva: form.codigoIva || null,
      unidad: form.unidad.trim() || null,
      precioUnitario: Number(form.precioUnitario) || 0,
      precioCompra: form.precioCompra.trim() === "" ? 0 : Number(form.precioCompra),
      controlarStock: form.controlarStock,
    };
    if (editando) await api.put(`/productos/${editando.id}`, cuerpo);
    else await api.post("/productos", cuerpo);
    setAbierto(false);
    toast("Artículo guardado.", "ok");
    buscar();
  }

  const productos = pagina?.elementos ?? null;

  const columnas: Columna<Producto>[] = [
    { clave: "ref", titulo: "Código", render: (p) => (p.referencia ? <strong className="mono">{p.referencia}</strong> : <span className="muted">—</span>) },
    {
      clave: "nombre",
      titulo: "Artículo",
      render: (p) => (
        <span>
          {p.nombre}
          {!p.activo && <span className="muted" style={{ marginLeft: 8, fontSize: 12 }}>(inactivo)</span>}
        </span>
      ),
    },
    { clave: "familia", titulo: "Familia", render: (p) => p.familia ?? <span className="muted">—</span> },
    { clave: "venta", titulo: "Venta", numerica: true, render: (p) => eurPrecio(p.precioUnitario) },
    { clave: "iva", titulo: "IVA", numerica: true, render: (p) => `${p.porcentajeIva}%` },
    { clave: "stock", titulo: "Stock", numerica: true, render: (p) => (p.controlarStock ? p.stock : <span className="muted">—</span>) },
  ];

  const ivaFamilia = useMemo(() => familias.find((f) => f.id === form.familiaId)?.codigoIvaDefecto ?? null, [familias, form.familiaId]);

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Artículos</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo artículo</button>
      </div>

      <div style={{ display: "flex", flexWrap: "wrap", gap: 10, alignItems: "center", marginBottom: 14 }}>
        <input
          placeholder="Buscar por nombre o código…"
          value={texto}
          onChange={(e) => setTexto(e.target.value)}
          style={{ maxWidth: 280 }}
        />
        <select value={familiaFiltro} onChange={(e) => setFamiliaFiltro(e.target.value)} style={{ maxWidth: 240 }}>
          <option value="">Todas las familias</option>
          {familias.map((f) => (
            <option key={f.id} value={f.id}>{f.rutaCompleta}</option>
          ))}
        </select>
        <button className={incluirInactivos ? "btn small ghost" : "btn small secondary"} onClick={() => setIncluirInactivos((v) => !v)}>
          {incluirInactivos ? "Mostrando inactivos" : "Incluir inactivos"}
        </button>
        {pagina && <span className="muted" style={{ fontSize: 12.5, marginLeft: "auto" }}>{pagina.total} artículo{pagina.total === 1 ? "" : "s"}</span>}
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {productos === null && !error && <p className="muted">Cargando…</p>}

      {productos && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={productos} claveFila={(p) => p.id} onFila={abrirEdicion} vacio="Sin artículos." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nuevo artículo"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="p_nombre">Nombre</label>
          <input id="p_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="p_ref">Código / EAN</label>
              <input id="p_ref" value={form.referencia} onChange={(e) => setForm({ ...form, referencia: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="p_tipo">Tipo</label>
              <select id="p_tipo" value={form.tipo} onChange={(e) => setForm({ ...form, tipo: e.target.value as Tipo })}>
                <option value="Bien">Bien</option>
                <option value="Servicio">Servicio</option>
              </select>
            </div>
          </div>

          <label htmlFor="p_familia">Familia</label>
          <select id="p_familia" value={form.familiaId} onChange={(e) => elegirFamilia(e.target.value)}>
            <option value="">— Sin familia —</option>
            {familias.map((f) => (
              <option key={f.id} value={f.id}>{f.rutaCompleta}</option>
            ))}
          </select>

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="p_iva">IVA</label>
              <select id="p_iva" value={form.codigoIva} onChange={(e) => setForm({ ...form, codigoIva: e.target.value })}>
                <option value="">— Por defecto —</option>
                {impuestos.map((i) => (
                  <option key={i.codigo} value={i.codigo}>{i.nombre} ({i.porcentaje}%)</option>
                ))}
              </select>
              {ivaFamilia && form.codigoIva === ivaFamilia && (
                <span className="muted" style={{ fontSize: 11.5 }}>Heredado de la familia</span>
              )}
            </div>
            <div>
              <label htmlFor="p_unidad">Unidad</label>
              <input id="p_unidad" value={form.unidad} onChange={(e) => setForm({ ...form, unidad: e.target.value })} placeholder="ud, kg, h…" />
            </div>
          </div>

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="p_venta">Precio de venta (€)</label>
              <input id="p_venta" type="number" step="0.0001" value={form.precioUnitario} onChange={(e) => setForm({ ...form, precioUnitario: e.target.value })} />
            </div>
            <div>
              <label htmlFor="p_compra">Precio de compra (€)</label>
              <input id="p_compra" type="number" step="0.0001" value={form.precioCompra} onChange={(e) => setForm({ ...form, precioCompra: e.target.value })} placeholder="Opcional" />
            </div>
          </div>

          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 14 }}>
            <input type="checkbox" style={{ width: "auto" }} checked={form.controlarStock} onChange={(e) => setForm({ ...form, controlarStock: e.target.checked })} />
            Controlar stock de este artículo
          </label>
        </Modal>
      )}
    </div>
  );
}
