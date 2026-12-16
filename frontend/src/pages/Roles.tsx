import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Rol {
  codigo: string;
  nombre: string;
  esSistema: boolean;
  permisos: string[];
}
interface Permiso {
  codigo: string;
  nombre: string;
  grupo: string;
}

export function Roles() {
  const toast = useToast();
  const [roles, setRoles] = useState<Rol[] | null>(null);
  const [permisos, setPermisos] = useState<Permiso[]>([]);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Rol | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [nombre, setNombre] = useState("");
  const [sel, setSel] = useState<Set<string>>(new Set());

  const cargar = useCallback(() => {
    api.get<Rol[]>("/roles").then(setRoles).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Permiso[]>("/permisos").then(setPermisos).catch(() => setPermisos([]));
  }, []);

  // Permisos agrupados por su grupo, respetando el orden de aparición.
  const grupos = useMemo(() => {
    const m = new Map<string, Permiso[]>();
    for (const p of permisos) {
      if (!m.has(p.grupo)) m.set(p.grupo, []);
      m.get(p.grupo)!.push(p);
    }
    return [...m.entries()];
  }, [permisos]);

  function abrirNuevo() {
    setNombre("");
    setSel(new Set());
    setEditando(null);
    setAbierto(true);
  }
  function abrirRol(r: Rol) {
    if (r.esSistema) return; // los roles de sistema no se editan
    setNombre(r.nombre);
    setSel(new Set(r.permisos));
    setEditando(r);
    setAbierto(true);
  }
  function alternar(codigo: string) {
    setSel((s) => {
      const n = new Set(s);
      if (n.has(codigo)) n.delete(codigo);
      else n.add(codigo);
      return n;
    });
  }
  async function guardar() {
    const cuerpo = { nombre: nombre.trim(), permisos: [...sel] };
    if (editando) await api.put(`/roles/${editando.codigo}`, cuerpo);
    else await api.post("/roles", cuerpo);
    setAbierto(false);
    toast("Rol guardado.", "ok");
    cargar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar el rol «${editando.nombre}»?`)) return;
    try {
      await api.del(`/roles/${editando.codigo}`);
      setAbierto(false);
      toast("Rol eliminado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  const columnas: Columna<Rol>[] = [
    { clave: "nombre", titulo: "Rol", render: (r) => <strong>{r.nombre}</strong> },
    { clave: "tipo", titulo: "Tipo", render: (r) => (r.esSistema ? <span className="pill">Sistema</span> : <span className="pill ok">Personalizado</span>) },
    { clave: "permisos", titulo: "Permisos", numerica: true, render: (r) => r.permisos.length },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Roles y permisos</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo rol</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {roles === null && !error && <p className="muted">Cargando…</p>}

      {roles && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={roles} claveFila={(r) => r.codigo} onFila={abrirRol} vacio="Sin roles." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nuevo rol"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="r_nombre">Nombre del rol</label>
          <input id="r_nombre" value={nombre} onChange={(e) => setNombre(e.target.value)} placeholder="p. ej. Contabilidad" />
          {grupos.map(([grupo, lista]) => (
            <div key={grupo} style={{ marginTop: 14 }}>
              <div style={{ fontSize: 12.5, fontWeight: 700, color: "var(--muted)", margin: "6px 0" }}>{grupo}</div>
              <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 6 }}>
                {lista.map((p) => (
                  <label key={p.codigo} style={{ display: "flex", alignItems: "center", gap: 8, margin: 0, fontSize: 13, color: "var(--ink)" }}>
                    <input type="checkbox" style={{ width: "auto" }} checked={sel.has(p.codigo)} onChange={() => alternar(p.codigo)} />
                    {p.nombre}
                  </label>
                ))}
              </div>
            </div>
          ))}
          {editando && (
            <div style={{ marginTop: 16, textAlign: "right" }}>
              <button type="button" className="btn small secondary" onClick={eliminar} style={{ color: "var(--neg)" }}>Eliminar rol</button>
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}
