import { useState } from 'react'
import { NavLink, useLocation } from 'react-router-dom'
import { modulePaths, useAuth } from '@/features/auth'
import type { ModuleGroup, ModuleLink } from '@/features/auth'

const Chevron = () => (
  <svg className="admin-nav__chevron" viewBox="0 0 24 24" width="16" height="16" aria-hidden="true" focusable="false">
    <path d="M9 6l6 6-6 6" stroke="currentColor" strokeWidth="2.25" strokeLinecap="round" strokeLinejoin="round" fill="none" />
  </svg>
)

// `end` on every link but the current one: a module under another's path must not mark both.
const item = (module: ModuleLink, current: ModuleLink | undefined) => (
  <li key={module.path}>
    <NavLink to={module.path} end={module !== current}>
      {module.label}
    </NavLink>
  </li>
)

/** The modules in menu order, with each run of one group gathered together. */
function sections(modules: ModuleLink[]) {
  const result: { group?: ModuleGroup; modules: ModuleLink[] }[] = []
  for (const module of modules) {
    const last = result[result.length - 1]
    if (module.group && last?.group === module.group) last.modules.push(module)
    else result.push({ group: module.group, modules: [module] })
  }
  return result
}

/** The sidebar's module links. Every group folds away; arriving on one of its pages opens it. */
export function AdminNavList() {
  const { can } = useAuth()
  const { pathname } = useLocation()
  // The longest path that fits: the cash count is under the Sales list's path but is a page of its own.
  const current = modulePaths
    .filter((module) => pathname === module.path || pathname.startsWith(`${module.path}/`))
    .sort((a, b) => b.path.length - a.path.length)[0]
  const currentGroup = current?.group
  const link = (module: ModuleLink) => item(module, current)

  const [opened, setOpened] = useState<ModuleGroup[]>(currentGroup ? [currentGroup] : [])
  // A new page opens its group; on the same page, a group the user folded stays folded.
  const [seenPath, setSeenPath] = useState(pathname)
  if (seenPath !== pathname) {
    setSeenPath(pathname)
    if (currentGroup && !opened.includes(currentGroup)) setOpened([...opened, currentGroup])
  }

  return (
    <ul className="admin-nav__list">
      {sections(modulePaths.filter((module) => can(module.permission))).map(({ group, modules }) => {
        // A group of one would only add a click.
        if (!group || modules.length === 1) return modules.map(link)

        const open = opened.includes(group)
        const id = `admin-nav-${group.toLowerCase()}`
        return (
          <li key={group}>
            <button
              type="button"
              className={!open && group === currentGroup ? 'admin-nav__group admin-nav__group--current' : 'admin-nav__group'}
              aria-expanded={open}
              aria-controls={id}
              onClick={() => setOpened(open ? opened.filter((g) => g !== group) : [...opened, group])}
            >
              {group}
              <Chevron />
            </button>
            <ul id={id} className="admin-nav__list admin-nav__sublist" hidden={!open}>
              {modules.map(link)}
            </ul>
          </li>
        )
      })}
    </ul>
  )
}
