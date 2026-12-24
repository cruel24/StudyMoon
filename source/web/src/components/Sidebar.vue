<template>
  <aside class="sidebar" data-tour="sidebar" :class="{ collapsed: state.ui.leftCollapsed }" :style="{ width: state.ui.leftCollapsed ? '0px' : state.ui.leftWidth + 'px' }">
    <div class="side-inner" :style="{ width: state.ui.leftWidth + 'px' }">
      <div class="side-top">
        <button class="new-note-btn" @click="newNote()">
          <PenLine :size="15" />
          <span>新建笔记</span>
          <span class="kbd">Ctrl N</span>
        </button>
        <button class="capture-btn" title="快速截图收集（Alt + Q）" @click="triggerCapture">
          <ScanLine :size="17" />
        </button>
      </div>

      <div class="side-search field">
        <Search :size="14" />
        <input v-model="state.nav.search" placeholder="筛选笔记、标签…" spellcheck="false" />
        <button v-if="state.nav.search" class="clear-search" @click="state.nav.search = ''"><X :size="13" /></button>
      </div>

      <div ref="sideScrollEl" class="side-scroll" @scroll.passive="onSideScroll">
        <nav class="nav-list">
          <button :class="{ active: state.nav.view === 'home' }" @click="setView('home')">
            <House :size="15" /><span>首页</span>
          </button>
          <button :class="{ active: state.nav.recent }" @click="goRecent">
            <History :size="15" /><span>最近使用</span>
          </button>
          <button :class="{ active: state.nav.view === 'favorites' }" @click="setView('favorites')">
            <Star :size="15" /><span>我的收藏</span><span class="row-count">{{ favoriteCount }}</span>
          </button>
          <button :class="{ active: state.nav.view === 'review' }" @click="setView('review')">
            <CalendarClock :size="15" /><span>今日复习</span>
            <span v-if="dueCount" class="badge amber">{{ dueCount }}</span>
          </button>
          <button :class="{ active: state.nav.view === 'mistakes' }" data-testid="nav-mistakes" title="错题本：点击图片可预览 / 小窗批注" @click="setView('mistakes')">
            <NotebookPen :size="15" /><span>错题本</span><span class="row-count">{{ state.mistakes.length }}</span>
          </button>
          <button :class="{ active: state.nav.view === 'time' }" data-testid="nav-time" @click="setView('time')">
            <Clock3 :size="15" /><span>学习时间</span><span class="row-count">统计</span>
          </button>
          <button :class="{ active: state.nav.view === 'inbox' }" @click="setView('inbox')">
            <Inbox :size="15" /><span>收集箱</span>
            <span v-if="state.inbox.length" class="badge">{{ state.inbox.length }}</span>
          </button>
          <button :class="{ active: state.nav.view === 'docs' }" data-testid="nav-docs" title="资料库：拖入 照片 / PDF / Word，在软件内阅读、刷题、整理" @click="setView('docs')">
            <FileText :size="15" /><span>资料库</span><span class="row-count">{{ state.documents.length }}</span>
          </button>
          <button :class="{ active: isAllActive }" @click="goAll">
            <Files :size="15" /><span>全部笔记</span><span class="row-count">{{ activeNotes.length }}</span>
          </button>
          <button :class="{ active: state.nav.view === 'trash' }" @click="setView('trash')">
            <Trash2 :size="15" /><span>回收站</span><span v-if="trashedNotes.length" class="row-count">{{ trashedNotes.length }}</span>
          </button>
        </nav>

        <div class="side-divider"></div>

        <!-- 学科：支持新建/重命名/删除、把笔记拖到学科、把学科拖到文件夹 -->
        <section class="tree-sec">
          <div class="sec-head" role="button" tabindex="0" @click="state.expanded.subjects = !state.expanded.subjects" @keydown="onRowKeydown($event, () => state.expanded.subjects = !state.expanded.subjects)">
            <ChevronDown :size="13" class="chev" :class="{ closed: !state.expanded.subjects }" />
            <span>学科</span>
            <span class="sec-count">{{ subjectList.length }}</span>
            <span class="spacer"></span>
            <button class="sec-action" title="新建自定义学科" @click.stop="startAddSubject"><Plus :size="14" /></button>
          </div>
          <div v-show="state.expanded.subjects" class="sec-body subject-wrap">
            <div v-if="subjectEdit" class="folder-edit-row">
              <input ref="subjectInput" v-model="subjectEdit.name" maxlength="16" placeholder="学科名称，如：有机化学" spellcheck="false"
                     @keydown.enter="imeEnter($event, commitSubject)" @keydown.esc.prevent="cancelSubjectEdit" @blur="commitSubject" />
            </div>
            <div class="subject-grid" :class="{ 'drag-over': dragOverSubjectRoot }"
                 @dragover.prevent="onSubjectRootDragOver" @dragleave="onSubjectRootDragLeave" @drop.prevent="onSubjectRootDrop">
              <div v-for="s in unassignedSubjects" :key="s.name" class="subject-item draggable"
                   :class="{ active: state.nav.subject === s.name, empty: !subjectCounts[s.name], dragging: dragSubjectName === s.name, 'drag-over': dragOverSubject === s.name }"
                   role="button" tabindex="0" :aria-current="state.nav.subject === s.name ? 'true' : undefined"
                   draggable="true" :title="'点击筛选「' + s.name + '」；可把笔记拖到这里；右键管理'"
                   @click="filterSubject(s.name)" @contextmenu.prevent="openSubjectMenu($event, s)"
                   @keydown="onRowKeydown($event, () => filterSubject(s.name))"
                   @dragstart.stop="onSubjectDragStart($event, s.name)" @dragend="clearDragState"
                   @dragover.stop.prevent="onSubjectDragOver($event, s.name)" @dragleave.stop="onSubjectDragLeave($event, s.name)" @drop.stop.prevent="onSubjectDrop($event, s.name)">
                <span class="dot" :style="{ background: s.color }"></span>
                <span class="label">{{ s.name }}</span>
                <span class="row-count">{{ subjectCounts[s.name] || 0 }}</span>
              </div>
            </div>
            <div v-if="!unassignedSubjects.length" class="tree-empty">全部学科已归入文件夹；拖回此处可移出，或点 + 新建</div>
            <div class="subject-tip">{{ state.settings.stage ? '阶段：' + state.settings.stage + ' · ' : '' }}拖笔记到学科归类 · 拖学科到文件夹</div>
          </div>
        </section>

        <!-- 文件夹 -->
        <section class="tree-sec">
          <div class="sec-head" role="button" tabindex="0" @click="state.expanded.folders = !state.expanded.folders" @keydown="onRowKeydown($event, () => state.expanded.folders = !state.expanded.folders)">
            <ChevronDown :size="13" class="chev" :class="{ closed: !state.expanded.folders }" />
            <span>文件夹</span>
            <span class="sec-count">{{ state.folders.length }}</span>
            <span class="spacer"></span>
            <button class="sec-action" title="新建文件夹" @click.stop="startAddFolder(null)"><Plus :size="14" /></button>
          </div>
          <div v-show="state.expanded.folders" class="sec-body folder-tree">
            <div v-if="folderEdit" class="folder-edit-row">
              <input ref="folderInput" v-model="folderEdit.name" maxlength="20" placeholder="文件夹名称" @keydown.enter="imeEnter($event, commitFolder)" @keydown.esc.prevent="folderEdit = null" @blur="commitFolder" />
              <span v-if="folderEdit.parentId" class="faint hint">在「{{ folderName(folderEdit.parentId) }}」中</span>
            </div>
            <template v-for="root in folderTree" :key="root.id">
              <div class="folder-row" :class="{ active: state.nav.folderId === root.id, 'drag-over': dragOverFolder === root.id }" :draggable="true"
                   role="button" tabindex="0" :aria-current="state.nav.folderId === root.id ? 'true' : undefined"
                   @click="filterFolder(root.id)" @contextmenu.prevent="openFolderMenu($event, root)"
                   @keydown="onRowKeydown($event, () => filterFolder(root.id))"
                   @dragstart="onFolderDragStart($event, root)" @dragend="clearDragState" @dragover.prevent="onFolderDragOver($event, root)" @dragleave="dragOverFolder = ''" @drop.prevent="onFolderDrop($event, root)">
                <FolderOpen v-if="state.nav.folderId === root.id" :size="15" :style="{ color: root.color }" />
                <Folder v-else :size="15" :style="{ color: root.color }" />
                <span class="label">{{ root.name }}</span>
                <span class="row-count">{{ folderTotalCount(root) }}</span>
                <button class="row-add" title="新建子文件夹" @click.stop="startAddFolder(root.id)"><Plus :size="13" /></button>
              </div>
              <div v-for="sub in (subjectsByFolder[root.id] || [])" :key="'sub-' + sub.name" class="folder-subject-row"
                   :class="{ active: state.nav.subject === sub.name, 'drag-over': dragOverSubject === sub.name, dragging: dragSubjectName === sub.name }"
                   role="button" tabindex="0" :aria-current="state.nav.subject === sub.name ? 'true' : undefined"
                   draggable="true" title="已归入该文件夹的学科；点击筛选，拖动可换文件夹或移出"
                   @click="filterSubject(sub.name)" @contextmenu.prevent="openSubjectMenu($event, sub)"
                   @keydown="onRowKeydown($event, () => filterSubject(sub.name))"
                   @dragstart.stop="onSubjectDragStart($event, sub.name)" @dragend="clearDragState"
                   @dragover.stop.prevent="onSubjectDragOver($event, sub.name)" @dragleave.stop="onSubjectDragLeave($event, sub.name)" @drop.stop.prevent="onSubjectDrop($event, sub.name)">
                <CornerDownRight :size="12" class="faint" />
                <span class="dot sm" :style="{ background: sub.color }"></span>
                <span class="label">{{ sub.name }}</span>
                <span class="row-count">{{ subjectCounts[sub.name] || 0 }}</span>
              </div>
              <template v-for="child in (root.children || [])" :key="'child-group-' + child.id">
                <div class="folder-row child" :class="{ active: state.nav.folderId === child.id, 'drag-over': dragOverFolder === child.id }" :draggable="true"
                     role="button" tabindex="0" :aria-current="state.nav.folderId === child.id ? 'true' : undefined"
                     @click="filterFolder(child.id)" @contextmenu.prevent="openFolderMenu($event, child)"
                     @keydown="onRowKeydown($event, () => filterFolder(child.id))"
                     @dragstart="onFolderDragStart($event, child)" @dragend="clearDragState" @dragover.prevent="onFolderDragOver($event, child)" @dragleave="dragOverFolder = ''" @drop.prevent="onFolderDrop($event, child)">
                  <CornerDownRight :size="13" class="faint" />
                  <span class="dot sm" :style="{ background: child.color }"></span>
                  <span class="label">{{ child.name }}</span>
                  <span class="row-count">{{ folderCounts[child.id] || 0 }}</span>
                </div>
                <div v-for="sub in (subjectsByFolder[child.id] || [])" :key="'sub-' + child.id + '-' + sub.name" class="folder-subject-row child"
                     :class="{ active: state.nav.subject === sub.name, 'drag-over': dragOverSubject === sub.name, dragging: dragSubjectName === sub.name }"
                     role="button" tabindex="0" :aria-current="state.nav.subject === sub.name ? 'true' : undefined"
                     draggable="true" title="已归入该子文件夹的学科；点击筛选，拖动可换文件夹或移出"
                     @click="filterSubject(sub.name)" @contextmenu.prevent="openSubjectMenu($event, sub)"
                     @keydown="onRowKeydown($event, () => filterSubject(sub.name))"
                     @dragstart.stop="onSubjectDragStart($event, sub.name)" @dragend="clearDragState"
                     @dragover.stop.prevent="onSubjectDragOver($event, sub.name)" @dragleave.stop="onSubjectDragLeave($event, sub.name)" @drop.stop.prevent="onSubjectDrop($event, sub.name)">
                  <CornerDownRight :size="12" class="faint" />
                  <span class="dot sm" :style="{ background: sub.color }"></span>
                  <span class="label">{{ sub.name }}</span>
                  <span class="row-count">{{ subjectCounts[sub.name] || 0 }}</span>
                </div>
              </template>
            </template>
            <button v-if="!state.folders.length" class="tree-empty" @click="startAddFolder(null)">还没有文件夹，点击新建</button>
            <div class="subject-tip" v-if="state.folders.length">可把左侧学科直接拖到文件夹上归类</div>
          </div>
        </section>

        <!-- 标签：支持拖动标签到分组归类 -->
        <section class="tree-sec">
          <div class="sec-head" role="button" tabindex="0" @click="state.expanded.tags = !state.expanded.tags" @keydown="onRowKeydown($event, () => state.expanded.tags = !state.expanded.tags)">
            <ChevronDown :size="13" class="chev" :class="{ closed: !state.expanded.tags }" />
            <span>标签</span>
            <span class="sec-count">{{ allTags.length }}</span>
            <span class="spacer"></span>
            <button class="sec-action" title="新建标签分组（拖动标签到分组即可归类）" @click.stop="startAddTagGroup"><Plus :size="14" /></button>
          </div>
          <div v-show="state.expanded.tags" class="sec-body tag-manage">
            <div v-if="tagGroupEdit" class="folder-edit-row">
              <input ref="tagGroupInput" v-model="tagGroupEdit.name" maxlength="20" placeholder="分组名称，如：重点复习" spellcheck="false"
                     @keydown.enter="imeEnter($event, commitTagGroup)" @keydown.esc.prevent="cancelTagGroupEdit" @blur="commitTagGroup" />
            </div>
            <div v-for="g in tagGroupList" :key="g.id" class="tag-group">
              <div class="tag-group-row" :class="{ active: state.nav.tagGroup === g.id, 'drag-over': dragOverGroup === g.id }"
                   role="button" tabindex="0" :aria-current="state.nav.tagGroup === g.id ? 'true' : undefined"
                   @click="filterTagGroup(g.id)" @contextmenu.prevent="openTagGroupMenu($event, g)"
                   @keydown="onRowKeydown($event, () => filterTagGroup(g.id))"
                   @dragover.prevent="onTagGroupDragOver($event, g.id)" @dragleave="onTagGroupDragLeave($event, g.id)" @drop.prevent="onTagGroupDrop($event, g.id)">
                <button class="tg-toggle" :title="isTagGroupOpen(g.id) ? '收起分组' : '展开分组'" @click.stop="toggleTagGroup(g.id)">
                  <ChevronDown :size="12" class="chev" :class="{ closed: !isTagGroupOpen(g.id) }" />
                </button>
                <span class="tg-dot" :style="{ background: g.color }"></span>
                <span class="label">{{ g.name }}</span>
                <span class="row-count">{{ g.noteCount }}</span>
              </div>
              <div v-show="isTagGroupOpen(g.id)" class="tag-group-body" :class="{ 'drag-over': dragOverGroup === g.id }"
                   @dragover.prevent="onTagGroupDragOver($event, g.id)" @dragleave="onTagGroupDragLeave($event, g.id)" @drop.prevent="onTagGroupDrop($event, g.id)">
                <button v-for="t in g.tags" :key="t.name" class="tag-chip draggable" draggable="true"
                        :class="{ active: state.nav.tag === t.name, dragging: dragTagName === t.name }"
                        title="拖动可调整分组，点击筛选" @click="filterTag(t.name)"
                        @dragstart="onTagDragStart($event, t.name)" @dragend="onTagDragEnd">
                  #{{ t.name }}<span>{{ t.count }}</span>
                </button>
                <span v-if="!g.tags.length" class="tg-empty">把标签拖到这里归类</span>
              </div>
            </div>
            <div class="tag-ungrouped" :class="{ 'drag-over': dragOverGroup === '__ungrouped__' }"
                 @dragover.prevent="onTagGroupDragOver($event, '__ungrouped__')" @dragleave="onTagGroupDragLeave($event, '__ungrouped__')" @drop.prevent="onTagGroupDrop($event, '__ungrouped__')">
              <div v-if="tagGroupList.length" class="tg-ungrouped-title">未分组<span>{{ ungroupedTags.length }}</span></div>
              <div class="tag-cloud">
                <button v-for="t in (tagGroupList.length ? ungroupedTags : ungroupedTags.slice(0, 14))" :key="t.name" class="tag-chip draggable" draggable="true"
                        :class="{ active: state.nav.tag === t.name, dragging: dragTagName === t.name }"
                        :title="tagGroupList.length ? '拖动到分组即可归类，点击筛选' : '点击筛选；新建分组后可拖动归类'" @click="filterTag(t.name)"
                        @dragstart="onTagDragStart($event, t.name)" @dragend="onTagDragEnd">
                  #{{ t.name }}<span>{{ t.count }}</span>
                </button>
                <span v-if="!allTags.length" class="faint tree-empty">给笔记加上标签后，会在这里汇聚</span>
                <span v-else-if="tagGroupList.length && !ungroupedTags.length" class="tg-empty">所有标签都已分组</span>
              </div>
            </div>
          </div>
        </section>

        <div class="side-divider"></div>

        <!-- V11.0 资料库：照片 / PDF / Word 文档 -->
        <section v-if="state.documents.length || state.nav.view === 'docs'" class="tree-sec docs-sec">
          <div class="sec-head" role="button" tabindex="0" @click="docsOpen = !docsOpen" @keydown="onRowKeydown($event, () => docsOpen = !docsOpen)">
            <ChevronDown :size="13" class="chev" :class="{ closed: !docsOpen }" />
            <span>资料文档</span>
            <span class="sec-count">{{ state.documents.length }}</span>
            <span class="spacer"></span>
            <button class="sec-action" title="导入 照片 / PDF / Word 资料" @click.stop="importDocsPick"><Plus :size="14" /></button>
          </div>
          <div v-show="docsOpen" class="doc-list-wrap">
            <div v-for="d in state.documents" :key="d.id" class="doc-item" :class="{ active: state.nav.view === 'docs' && d.id === state.activeDocId, error: d.status === 'error' }"
                 role="button" tabindex="0" :aria-current="(state.nav.view === 'docs' && d.id === state.activeDocId) ? 'true' : undefined"
                 @click="openDocument(d.id)" @contextmenu.prevent.stop="openDocMenu($event, d)" :title="d.filename || d.title"
                 @keydown="onRowKeydown($event, () => openDocument(d.id))">
              <FileText :size="13" class="doc-ico" />
              <span class="doc-name">{{ d.title || d.filename || '未命名资料' }}</span>
              <span v-if="d.status === 'parsing'" class="doc-st parsing">解析中</span>
              <span v-else-if="d.status === 'error'" class="doc-st error">失败</span>
              <span v-else class="row-count">{{ (d.stats && d.stats.questions) || 0 }}题</span>
              <button class="doc-del" title="删除资料（保留已整理的笔记）" @click.stop="removeDocFromSidebar(d)"><X :size="11" /></button>
            </div>
            <button class="doc-import-row" @click="importDocsPick"><Plus :size="12" /><span>导入 照片 / PDF / Word</span></button>
          </div>
        </section>

        <div class="side-divider" v-if="state.documents.length || state.nav.view === 'docs'"></div>

        <!-- 笔记列表 -->
        <section class="notes-sec" ref="notesSecEl">
          <div class="sec-head" role="button" tabindex="0" @click="state.expanded.notes = !state.expanded.notes" @keydown="onRowKeydown($event, () => state.expanded.notes = !state.expanded.notes)">
            <ChevronDown :size="13" class="chev" :class="{ closed: !state.expanded.notes }" />
            <span>{{ navTitle }}</span>
            <span class="sec-count">{{ filteredNotes.length }}</span>
            <span class="spacer"></span>
            <button v-if="hasFilter" class="sec-action text" @click.stop="clearFilters">清除筛选</button>
          </div>
          <div v-show="state.expanded.notes" class="note-list">
            <div v-for="n in filteredNotes" :key="n.id" class="note-item" :class="{ active: n.id === state.currentId, trashed: !!n.deletedAt }" draggable="true"
                 role="button" tabindex="0" :aria-current="n.id === state.currentId ? 'true' : undefined"
                 @click="selectNote(n.id)" @contextmenu.prevent="openNoteMenu($event, n)" @dragstart="onNoteDragStart($event, n)" @dragend="clearDragState"
                 @keydown="onRowKeydown($event, () => selectNote(n.id))">
              <div class="note-top">
                <span class="note-dot" :style="{ background: subjectColors[n.subject] || subjectColors['其他'] || colorForSubject(n.subject) }"></span>
                <span class="note-title"><MathText :text="n.title || '未命名笔记'" :break-lines="false" /></span>
                <Star v-if="n.favorite && !n.deletedAt" :size="12" class="fav-star" fill="currentColor" />
              </div>
              <div class="note-preview"><MathText :text="n.preview || '还没有正文内容'" /></div>
              <div class="note-meta">
                <span>{{ n.subject || '其他' }}</span>
                <span class="sep">·</span>
                <span class="type-tag" :class="{ knowledge: n.contentType === 'knowledge' }">{{ n.contentType === 'knowledge' ? '知识点' : '题目' }}</span>
                <span class="sep">·</span>
                <span>{{ relTime(n.updatedAt) }}</span>
                <span v-if="n.deletedAt" class="pill pink" style="margin-left:auto">已删除</span>
              </div>
            </div>
            <div v-if="!filteredNotes.length" class="note-empty">
              <div class="empty-orb"><FileText :size="20" /></div>
              <p>{{ emptyText }}</p>
              <button class="btn sm" @click="newNote()">新建笔记</button>
            </div>
          </div>
        </section>
        <div style="height: 22px"></div>
      </div>

      <div class="side-foot">
        <button class="foot-btn" @click="toggleTheme">
          <Sun v-if="state.ui.theme === 'dark'" :size="14" /><Moon v-else :size="14" />
          <span>{{ state.ui.theme === 'dark' ? '浅色模式' : '深色模式' }}</span>
        </button>
        <button class="foot-btn" data-tour="settings-btn" @click="state.modals.settings = true"><Settings :size="14" /><span>设置</span></button>
      </div>
    </div>
    <div v-if="!state.ui.leftCollapsed" class="side-resizer" @mousedown="startResize"></div>
  </aside>

  <!-- 移动到文件夹 -->
  <Teleport to="body">
    <div v-if="moveNote" class="modal-mask" @mousedown.self="moveNote = null">
      <div ref="panelRef" class="modal" style="width: 380px" role="dialog" aria-modal="true" aria-label="移动到文件夹">
        <div class="modal-head"><div><h3>移动到文件夹</h3><div class="sub"><MathText :text="moveNote.title" :break-lines="false" /></div></div></div>
        <div class="modal-body move-list">
          <button class="move-row" :class="{ active: !moveNote.folderId }" @click="doMove(null)"><Folder :size="15" /><span>未分类</span></button>
          <template v-for="root in folderTree" :key="root.id">
            <button class="move-row" :class="{ active: moveNote.folderId === root.id }" @click="doMove(root.id)"><Folder :size="15" :style="{ color: root.color }" /><span>{{ root.name }}</span></button>
            <button v-for="c in root.children" :key="c.id" class="move-row child" :class="{ active: moveNote.folderId === c.id }" @click="doMove(c.id)"><CornerDownRight :size="13" /><span>{{ c.name }}</span></button>
          </template>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<script setup>
import { computed, ref, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { House, History, Star, CalendarClock, NotebookPen, Inbox, Files, Trash2, ChevronDown, Folder, FolderOpen, Plus, Search, X, PenLine, ScanLine, Sun, Moon, Settings, CornerDownRight, FileText, FolderPlus, Edit3, Download, FolderInput, RotateCcw, Trash, Clock3, Palette, Copy, BookOpen } from 'lucide-vue-next'
import {
  state, activeNotes, trashedNotes, filteredNotes, folderTree, dueCount, subjectCounts, folderCounts, allTags,
  subjectList, unassignedSubjects, subjectsByFolder, subjectColors,
  tagGroupList, ungroupedTags, navTitle, filterSubject, filterFolder, filterTag, filterTagGroup, clearFilters, selectNote, newNote, setView, toggleTheme,
  saveFolder, deleteFolder, reorderFolders, moveNoteToFolder, trashNote, restoreNote, toggleFavorite, exportCurrentMd,
  saveTagGroup, deleteTagGroup, moveTagToGroup,
  saveSubject, deleteSubject, moveNoteToSubject, moveSubjectToFolder, updateSubjectColor,
  updateUi, toast, flushSave, openDocument, importDocsPick, deleteDocument, copyText, confirmDialog
} from '../store.js'
import { colorForSubject, SUBJECT_PALETTE } from '../lib/stages.js'
import { call, isHost } from '../lib/bridge.js'
import { loadMemory, saveMemory } from '../lib/memory.js'
import MathText from './MathText.vue'
import { openContextMenu } from '../lib/contextMenu.js'
import { imeEnter } from '../lib/ime.js'

const folderEdit = ref(null)
const folderInput = ref(null)
const subjectEdit = ref(null)
const subjectInput = ref(null)
const moveNote = ref(null)
const panelRef = ref(null)
let lastActive = null
const dragOverFolder = ref('')
const dragSubjectName = ref('')
const dragOverSubject = ref('')
const dragOverSubjectRoot = ref(false)
let dragNoteId = ''
let dragFolderId = ''
let subjectBlurLock = false
const tagGroupEdit = ref(null)
const tagGroupInput = ref(null)
const dragOverGroup = ref('')
const dragTagName = ref('')
const collapsedTagGroups = ref({})
let tagBlurLock = false
const docsOpen = ref(true)
const sideScrollEl = ref(null)
const notesSecEl = ref(null)
let sideScrollTimer = null
let filterScrollTimer = null
let sideScrollSaved = 0
let sideMemReady = false
function saveSideMemory() {
  if (!sideMemReady) return
  if (sideScrollTimer) { clearTimeout(sideScrollTimer); sideScrollTimer = null }
  const scrollTop = sideScrollEl.value ? Math.max(0, Math.round(sideScrollEl.value.scrollTop)) : sideScrollSaved
  sideScrollSaved = scrollTop
  saveMemory('panel:sidebar', {
    v: 1,
    scrollTop,
    docsOpen: !!docsOpen.value,
    collapsedTagGroups: collapsedTagGroups.value || {},
    expanded: { subjects: state.expanded.subjects !== false, folders: state.expanded.folders !== false, tags: state.expanded.tags !== false, notes: state.expanded.notes !== false }
  })
}
function onSideScroll() {
  if (!sideMemReady) return
  sideScrollSaved = sideScrollEl.value ? Math.max(0, Math.round(sideScrollEl.value.scrollTop)) : 0
  if (sideScrollTimer) clearTimeout(sideScrollTimer)
  sideScrollTimer = setTimeout(() => { sideScrollTimer = null; saveSideMemory() }, 160)
}
function flushSideMemory() {
  if (sideScrollTimer) { clearTimeout(sideScrollTimer); sideScrollTimer = null }
  saveSideMemory()
}

async function removeDocFromSidebar(d) {
  if (!d) return
  const ok = await confirmDialog({ title: '删除资料', message: `删除资料《${d.title || d.filename || ''}》？`, detail: '已整理出的笔记和错题会保留，删除后无法恢复原资料。', danger: true, confirmText: '删除资料' })
  if (ok) deleteDocument(d.id)
}

const favoriteCount = computed(() => activeNotes.value.filter(n => n.favorite).length)
const isAllActive = computed(() => state.nav.view === 'notes' && !state.nav.recent && !state.nav.subject && !state.nav.folderId && !state.nav.tag && !state.nav.tagGroup)
const hasFilter = computed(() => !!(state.nav.subject || state.nav.folderId || state.nav.tag || state.nav.tagGroup || state.nav.search))
// V11.3.9：点左侧学科 / 文件夹 / 标签筛选后，把笔记结果区滚到侧栏顶部；
// 否则笔记列表排在标签/资料区下方，小屏只露出第一张卡片，看起来像“计数 5 实际只有 1 题”。
const activeNavFilterKey = computed(() => [state.nav.subject || '', state.nav.folderId || '', state.nav.tag || '', state.nav.tagGroup || ''].join('\u001f'))
function revealFilteredNoteList() {
  if (!activeNavFilterKey.value.replace(/\u001f/g, '')) return
  state.expanded.notes = true
  nextTick(() => {
    const sc = sideScrollEl.value
    const sec = notesSecEl.value
    if (!sc || !sec) return
    const top = Math.max(0, sc.scrollTop + sec.getBoundingClientRect().top - sc.getBoundingClientRect().top - 4)
    const max = Math.max(0, sc.scrollHeight - sc.clientHeight)
    sc.scrollTop = Math.min(max, top)
    if (filterScrollTimer) clearTimeout(filterScrollTimer)
    filterScrollTimer = setTimeout(() => { filterScrollTimer = null; saveSideMemory() }, 380)
  })
}
watch(activeNavFilterKey, (val, old) => {
  if (!val || val === old) return
  revealFilteredNoteList()
})
const emptyText = computed(() => {
  if (state.nav.view === 'trash') return '回收站是空的'
  if (state.nav.view === 'favorites') return '还没有收藏的笔记'
  if (hasFilter.value) return '没有符合筛选条件的笔记'
  return '还没有笔记，开始记录第一道题吧'
})

function goRecent() {
  flushSave(); state.nav.view = 'notes'; state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''; state.nav.recent = true
}
function goAll() { state.nav.view = 'notes'; state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''; state.nav.recent = false; state.nav.search = '' }

// ---------- 标签分组：用户拖动归类（只改分组，不改笔记标签） ----------
function startAddTagGroup() {
  state.expanded.tags = true
  tagGroupEdit.value = { id: null, name: '' }
  nextTick(() => tagGroupInput.value && tagGroupInput.value.focus())
}
function startRenameTagGroup(g) {
  tagGroupEdit.value = { id: g.id, name: g.name }
  nextTick(() => tagGroupInput.value && tagGroupInput.value.select())
}
function cancelTagGroupEdit() { tagGroupEdit.value = null }
async function commitTagGroup() {
  if (tagBlurLock || !tagGroupEdit.value) return
  const { id, name } = tagGroupEdit.value
  const clean = String(name || '').trim()
  tagGroupEdit.value = null
  if (!clean) return
  tagBlurLock = true
  try { await saveTagGroup({ id, name: clean }) } finally { tagBlurLock = false }
}
function isTagGroupOpen(id) { return !collapsedTagGroups.value[id] }
function toggleTagGroup(id) { collapsedTagGroups.value = { ...collapsedTagGroups.value, [id]: !collapsedTagGroups.value[id] } }
function openTagGroupMenu(e, g) {
  openContextMenu(e, {
    title: g.name, subtitle: '标签分组', icon: Palette, tone: 'mint',
    items: [
      { group: '分组操作' },
      { label: '重命名分组', icon: Edit3, action: () => startRenameTagGroup(g) },
      { sep: true },
      { label: '删除分组', desc: '组内标签会移至未分组，不会删除标签', icon: Trash2, danger: true, action: () => deleteTagGroup(g.id) }
    ]
  })
}
function onTagDragStart(e, name) {
  dragTagName.value = name
  try {
    e.dataTransfer.setData('text/tag', name)
    e.dataTransfer.setData('text/plain', name)
    e.dataTransfer.effectAllowed = 'move'
  } catch (err) {}
}
function onTagDragEnd() { dragTagName.value = ''; dragOverGroup.value = '' }
function onTagGroupDragOver(e, gid) {
  if (!dragTagName.value && !(e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('text/tag'))) return
  if (e.dataTransfer) e.dataTransfer.dropEffect = 'move'
  dragOverGroup.value = gid
}
function onTagGroupDragLeave(e, gid) {
  if (dragOverGroup.value === gid && !(e.currentTarget && e.relatedTarget && e.currentTarget.contains(e.relatedTarget))) dragOverGroup.value = ''
}
async function onTagGroupDrop(e, gid) {
  dragOverGroup.value = ''
  let name = dragTagName.value
  if (!name) { try { name = e.dataTransfer.getData('text/tag') || '' } catch (err) {} }
  dragTagName.value = ''
  if (!name) return
  await moveTagToGroup(name, gid === '__ungrouped__' ? '' : gid)
}

async function triggerCapture() {
  if (!isHost) { toast('预览模式：在桌面版按 Alt + Q 即可框选屏幕并唤起收集窗口', 'info'); return }
  try { await call('requestCapture') } catch (e) { toast('无法唤起截图：' + (e.message || e), 'error') }
}

function folderName(id) { return (state.folders.find(f => f.id === id) || {}).name || '' }
function folderTotalCount(root) { return folderCounts.value[root.id] || 0 }

// ---------- V11.0 自定义学科管理 / 拖拽归类 ----------
function startAddSubject() {
  state.expanded.subjects = true
  subjectEdit.value = { oldName: '', name: '' }
  nextTick(() => subjectInput.value && subjectInput.value.focus())
}
function startRenameSubject(s) {
  subjectEdit.value = { oldName: s.name, name: s.name }
  nextTick(() => subjectInput.value && subjectInput.value.select())
}
function cancelSubjectEdit() { subjectEdit.value = null }
async function commitSubject() {
  if (subjectBlurLock || !subjectEdit.value) return
  const { oldName, name } = subjectEdit.value
  const clean = String(name || '').trim()
  subjectEdit.value = null
  if (!clean) return
  subjectBlurLock = true
  try { await saveSubject({ oldName, name: clean }) } finally { subjectBlurLock = false }
}
function openSubjectMenu(e, s) {
  const curIdx = SUBJECT_PALETTE.indexOf(s.color)
  const nextColor = SUBJECT_PALETTE[(curIdx + 1 + SUBJECT_PALETTE.length) % SUBJECT_PALETTE.length]
  const items = [
    { group: '学科操作' },
    { label: '重命名学科', icon: Edit3, action: () => startRenameSubject(s) },
    { label: '更换颜色', desc: '切换到下一个学科配色', icon: Palette, action: () => updateSubjectColor(s.name, nextColor) },
    { label: '复制学科名称', icon: Copy, action: () => copyText(s.name, { message: '已复制学科名称' }) }
  ]
  if (s.folderId) items.push({ label: '移出文件夹', desc: '回到未分组学科列表', icon: FolderInput, action: () => moveSubjectToFolder(s.name, '') })
  items.push({ sep: true })
  if (s.name !== '其他') items.push({ label: '删除学科', desc: '学科下的笔记会移至「其他」', icon: Trash2, danger: true, action: () => deleteSubject(s.name) })
  openContextMenu(e, { title: s.name, subtitle: '自定义学科', icon: Palette, tone: 'mint', items })
}
function onSubjectDragStart(e, name) {
  dragSubjectName.value = name
  try {
    e.dataTransfer.setData('text/subject', name)
    e.dataTransfer.setData('text/plain', name)
    e.dataTransfer.effectAllowed = 'move'
  } catch (err) {}
}
function onSubjectDragOver(e, name) {
  if (!dragNoteId) return
  if (e.dataTransfer) e.dataTransfer.dropEffect = 'move'
  dragOverSubject.value = name
}
function onSubjectDragLeave(e, name) {
  if (dragOverSubject.value === name && !(e.currentTarget && e.relatedTarget && e.currentTarget.contains(e.relatedTarget))) dragOverSubject.value = ''
}
async function onSubjectDrop(e, name) {
  dragOverSubject.value = ''
  if (!dragNoteId) return
  const id = dragNoteId; dragNoteId = ''
  if (id) await moveNoteToSubject(id, name)
}
function onSubjectRootDragOver(e) {
  if (!dragSubjectName.value) return
  if (e.dataTransfer) e.dataTransfer.dropEffect = 'move'
  dragOverSubjectRoot.value = true
}
function onSubjectRootDragLeave(e) {
  if (!(e.currentTarget && e.relatedTarget && e.currentTarget.contains(e.relatedTarget))) dragOverSubjectRoot.value = false
}
async function onSubjectRootDrop(e) {
  dragOverSubjectRoot.value = false
  const name = dragSubjectName.value
  dragSubjectName.value = ''
  if (name) await moveSubjectToFolder(name, '')
}
function clearDragState() {
  dragNoteId = ''; dragFolderId = ''; dragSubjectName.value = ''
  dragOverFolder.value = ''; dragOverSubject.value = ''; dragOverSubjectRoot.value = false
}

function startAddFolder(parentId) {
  const pid = parentId || null
  if (pid) {
    const parent = state.folders.find(f => f.id === pid)
    if (parent && parent.parentId) { toast('当前支持两级文件夹，请在顶层文件夹下新建子文件夹', 'info'); return }
  }
  state.expanded.folders = true
  folderEdit.value = { id: null, parentId: pid, name: '' }
  nextTick(() => folderInput.value && folderInput.value.focus())
}
function startRenameFolder(f) { folderEdit.value = { id: f.id, parentId: f.parentId, name: f.name }; nextTick(() => folderInput.value && folderInput.value.select()) }
let blurCommitLock = false
async function commitFolder() {
  if (blurCommitLock || !folderEdit.value) return
  const { id, parentId, name } = folderEdit.value
  const clean = (name || '').trim()
  folderEdit.value = null
  if (!clean) return
  blurCommitLock = true
  try {
    const existing = id ? state.folders.find(f => f.id === id) : null
    const palette = ['#c5b4ff', '#74e6cb', '#ffd18b', '#ffadbb', '#8fcaff', '#b9c2e6']
    await saveFolder(existing ? { ...existing, name: clean } : { id: null, name: clean, parentId, color: palette[state.folders.length % palette.length] })
  } finally { blurCommitLock = false }
}

function relTime(s) {
  if (!s) return ''
  const d = new Date(String(s).replace(' ', 'T'))
  const diff = Date.now() - d.getTime()
  if (diff < 60000) return '刚刚'
  if (diff < 3600000) return Math.floor(diff / 60000) + ' 分钟前'
  const today = new Date(); const day0 = new Date(today.getFullYear(), today.getMonth(), today.getDate()).getTime()
  const dd = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime()
  if (dd === day0) return '今天 ' + String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0')
  if (dd === day0 - 86400000) return '昨天'
  if (dd > day0 - 7 * 86400000) return Math.floor((day0 - dd) / 86400000) + ' 天前'
  return (d.getMonth() + 1) + '月' + d.getDate() + '日'
}

function openNoteMenu(e, n) {
  const items = []
  if (n.deletedAt) {
    items.push({ group: '回收站中的笔记' })
    items.push({ label: '恢复笔记', desc: '还原到原来的学科和文件夹', icon: RotateCcw, action: () => restoreNote(n.id) })
    items.push({ label: '彻底删除', desc: '无法恢复，请谨慎操作', icon: Trash, danger: true, action: async () => { if (await confirmDialog({ title: '彻底删除笔记', message: `彻底删除《${n.title || '未命名笔记'}》后无法恢复，确定吗？`, danger: true, confirmText: '彻底删除' })) { const { purgeNote } = await import('../store.js'); purgeNote(n.id) } } })
  } else {
    items.push({ group: '笔记操作' })
    items.push({ label: '打开编辑', desc: '在中间编辑区打开这篇笔记', icon: PenLine, action: () => selectNote(n.id) })
    items.push({ label: n.favorite ? '取消收藏' : '加入收藏', desc: n.favorite ? '从收藏夹移除' : '加入收藏夹，方便快速找到', icon: Star, checked: !!n.favorite, action: () => toggleFavorite(n.id) })
    items.push({ label: '移动到文件夹…', desc: '改变笔记所属文件夹', icon: FolderInput, action: () => { moveNote.value = JSON.parse(JSON.stringify(n)) } })
    items.push({ label: '复制笔记标题', desc: '只复制标题文字', icon: Copy, action: () => copyText(n.title || '未命名笔记', { message: '已复制笔记标题' }) })
    items.push({ sep: true })
    items.push({ label: '导出 Markdown', desc: '导出当前笔记为 .md 文件', icon: Download, action: async () => { await selectNote(n.id); exportCurrentMd() } })
    items.push({ label: '移入回收站', desc: '可在回收站中恢复', icon: Trash2, danger: true, action: () => trashNote(n.id) })
  }
  openContextMenu(e, { title: n.title || '未命名笔记', subtitle: (n.subject || '其他') + ' · ' + (n.contentType === 'knowledge' ? '知识点' : '题目'), icon: FileText, tone: n.deletedAt ? 'amber' : 'violet', items })
}
function openDocMenu(e, d) {
  const name = d.title || d.filename || '未命名资料'
  const items = [
    { group: '资料操作' },
    { label: '打开资料', desc: '恢复上次阅读位置与模式', icon: FolderOpen, action: () => openDocument(d.id) },
    { label: '复制资料标题', icon: Copy, action: () => copyText(name, { message: '已复制资料标题' }) },
    { sep: true },
    { label: '导入新资料…', desc: '选择 照片 / PDF / Word 文件导入', icon: Plus, action: () => importDocsPick() },
    { sep: true },
    { label: '删除资料', desc: '保留已整理的笔记与错题', icon: Trash2, danger: true, action: async () => { if (await confirmDialog({ title: '删除资料', message: `删除资料《${name}》？`, detail: '已整理出的笔记和错题会保留。', danger: true, confirmText: '删除资料' })) deleteDocument(d.id) } }
  ]
  openContextMenu(e, { title: name, subtitle: '照片 / PDF / Word 资料 · ' + ((d.stats && d.stats.questions) || 0) + ' 题', icon: BookOpen, tone: 'blue', items })
}
function openFolderMenu(e, f) {
  openContextMenu(e, {
    title: f.name, subtitle: '文件夹', icon: Folder, tone: 'amber',
    items: [
      { group: '文件夹操作' },
      ...(!f.parentId ? [{ label: '新建子文件夹', desc: '在这个文件夹下建立子级（最多两级）', icon: FolderPlus, action: () => startAddFolder(f.id) }] : []),
      { label: '重命名文件夹', icon: Edit3, action: () => startRenameFolder(f) },
      { sep: true },
      { label: '删除文件夹', desc: '其中的笔记会保留并回到未分类', icon: Trash2, danger: true, action: async () => {
        const childCount = (f.children || []).length
        const ok = await confirmDialog({
          title: '删除文件夹？',
          message: `删除文件夹「${f.name}」${childCount ? `及其 ${childCount} 个子文件夹` : ''}？`,
          detail: '其中的笔记会保留并移回「未分类」；删除后可在提示条中点击「撤销」恢复。',
          danger: true,
          confirmText: '删除文件夹'
        })
        if (ok) await deleteFolder(f.id)
      } }
    ]
  })
}
async function doMove(folderId) { const n = moveNote.value; moveNote.value = null; await moveNoteToFolder(n.id, folderId) }

function onNoteDragStart(e, n) {
  dragNoteId = n.id; dragSubjectName.value = ''; dragFolderId = ''
  try { e.dataTransfer.setData('text/plain', n.id); e.dataTransfer.effectAllowed = 'move' } catch (err) {}
}
function onFolderDragStart(e, f) {
  dragFolderId = f.id; dragNoteId = ''; dragSubjectName.value = ''
  try { e.dataTransfer.setData('text/folder', f.id); e.dataTransfer.effectAllowed = 'move' } catch (err) {}
}
function onFolderDragOver(e, f) {
  if (dragNoteId || dragFolderId || dragSubjectName.value) { if (e.dataTransfer) e.dataTransfer.dropEffect = 'move'; dragOverFolder.value = f.id }
}
async function onFolderDrop(e, f) {
  dragOverFolder.value = ''
  // 1) 学科拖入文件夹
  if (dragSubjectName.value) {
    const name = dragSubjectName.value; dragSubjectName.value = ''
    await moveSubjectToFolder(name, f.id)
    return
  }
  // 2) 笔记拖入文件夹
  if (dragNoteId && dragNoteId !== f.id) {
    const id = dragNoteId; dragNoteId = ''
    if (id) { await moveNoteToFolder(id, f.id); return }
  }
  // 3) 文件夹同级拖拽排序
  if (dragFolderId) {
    const src = state.folders.find(x => x.id === dragFolderId); dragFolderId = ''
    if (!src || src.id === f.id || src.parentId !== f.parentId) return
    const siblings = state.folders.filter(x => (x.parentId || null) === (f.parentId || null)).sort((a, b) => (a.sort || 0) - (b.sort || 0)).map(x => x.id)
    const from = siblings.indexOf(src.id), to = siblings.indexOf(f.id)
    if (from < 0 || to < 0) return
    siblings.splice(to, 0, siblings.splice(from, 1)[0])
    await reorderFolders(f.parentId, siblings)
  }
}

function startResize(e) {
  const startX = e.clientX, startW = state.ui.leftWidth
  const move = ev => { const w = Math.max(220, Math.min(380, startW + ev.clientX - startX)); updateUi({ leftWidth: Math.round(w) }) }
  const up = () => { window.removeEventListener('mousemove', move); window.removeEventListener('mouseup', up); document.body.style.cursor = ''; document.body.style.userSelect = '' }
  document.body.style.cursor = 'col-resize'; document.body.style.userSelect = 'none'
  window.addEventListener('mousemove', move); window.addEventListener('mouseup', up)
}

watch(docsOpen, () => { if (sideMemReady) saveSideMemory() })
watch(collapsedTagGroups, () => { if (sideMemReady) saveSideMemory() }, { deep: true })
watch(() => [state.expanded.subjects, state.expanded.folders, state.expanded.tags, state.expanded.notes], () => { if (sideMemReady) saveSideMemory() })
watch(() => state.currentId, (id) => {
  if (!id || !sideMemReady) return
  nextTick(() => {
    const wrap = sideScrollEl.value
    const el = wrap && wrap.querySelector('.note-item.active')
    if (!wrap || !el) return
    const r = el.getBoundingClientRect(), pr = wrap.getBoundingClientRect()
    if (r.top < pr.top + 4 || r.bottom > pr.bottom - 4) {
      try { el.scrollIntoView({ block: 'nearest' }) } catch (e) {}
    }
  })
})

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
function focusableIn(el) { return [...(el ? el.querySelectorAll(FOCUSABLE) : [])].filter(x => x.offsetParent !== null) }
function onRowKeydown(e, activate) {
  if (e.target !== e.currentTarget) return
  if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); activate() }
}
function onShellKeydown(e) {
  if (e.isComposing) return
  if (e.key === 'Escape') { if (moveNote.value) moveNote.value = null; return }
  if (e.key === 'Tab' && moveNote.value) {
    const list = focusableIn(panelRef.value)
    if (!list.length) { e.preventDefault(); return }
    e.preventDefault()
    const idx = list.indexOf(document.activeElement)
    const next = e.shiftKey ? (idx <= 0 ? list.length - 1 : idx - 1) : (idx < 0 || idx === list.length - 1 ? 0 : idx + 1)
    list[next].focus()
  }
}
watch(moveNote, (m) => {
  if (m) {
    lastActive = document.activeElement
    nextTick(() => { const list = focusableIn(panelRef.value); if (list.length) list[0].focus() })
  } else {
    const el = lastActive; lastActive = null
    if (el && typeof el.focus === 'function') { try { el.focus() } catch (e) {} }
  }
})
onMounted(() => {
  const saved = loadMemory('panel:sidebar', null)
  if (saved && typeof saved === 'object') {
    if (saved.docsOpen === false) docsOpen.value = false
    if (saved.collapsedTagGroups && typeof saved.collapsedTagGroups === 'object') collapsedTagGroups.value = { ...saved.collapsedTagGroups }
    if (saved.expanded && typeof saved.expanded === 'object') {
      for (const k of ['subjects', 'folders', 'tags', 'notes']) if (typeof saved.expanded[k] === 'boolean') state.expanded[k] = saved.expanded[k]
    }
    sideScrollSaved = Math.max(0, Number(saved.scrollTop) || 0)
  }
  nextTick(() => {
    // 等折叠状态应用、列表渲染完后再恢复滚动，避免恢复值被加载期 watcher 覆盖为 0
    if (sideScrollEl.value) sideScrollEl.value.scrollTop = sideScrollSaved
    sideMemReady = true
  })
  window.addEventListener('pagehide', flushSideMemory)
  window.addEventListener('blur', flushSideMemory)
  window.addEventListener('keydown', onShellKeydown, true)
})
onBeforeUnmount(() => {
  if (filterScrollTimer) { clearTimeout(filterScrollTimer); filterScrollTimer = null }
  flushSideMemory()
  window.removeEventListener('pagehide', flushSideMemory)
  window.removeEventListener('blur', flushSideMemory)
  window.removeEventListener('keydown', onShellKeydown, true)
})
</script>

<style scoped>
.sidebar {
  position: relative; flex-shrink: 0; height: 100%; min-height: 0; background: linear-gradient(180deg, var(--side), var(--side-2));
  border-right: 1px solid var(--line); transition: width var(--t-slow) var(--ease); overflow: visible; z-index: 20;
}
.side-inner { height: 100%; min-height: 0; display: flex; flex-direction: column; overflow: hidden; }
.sidebar.collapsed .side-inner { opacity: 0; pointer-events: none; }
.side-resizer { position: absolute; top: 0; right: -3px; width: 6px; height: 100%; cursor: col-resize; z-index: 5; }
.side-resizer:hover { background: linear-gradient(90deg, transparent, var(--accent-soft)); }

.side-top { display: flex; gap: 8px; padding: 12px 12px 8px; }
.new-note-btn {
  flex: 1; display: flex; align-items: center; gap: 8px; height: 36px; padding: 0 10px 0 12px; border-radius: 11px;
  background: linear-gradient(135deg, var(--accent), var(--accent-2)); color: var(--accent-ink); font-size: 13px; font-weight: 700;
  box-shadow: 0 6px 18px rgba(146, 124, 255, 0.25); transition: transform 120ms var(--ease), filter var(--t-fast), box-shadow var(--t-fast);
}
.new-note-btn:hover { filter: brightness(1.06); box-shadow: 0 8px 22px rgba(146, 124, 255, 0.34); }
.new-note-btn:active { transform: scale(0.97); }
.new-note-btn .kbd { margin-left: auto; color: var(--accent-ink); opacity: .6; background: rgba(255, 255, 255, 0.14); border-color: transparent; height: 18px; font-size: 10px; }
.capture-btn { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; background: var(--field); border: 1px solid var(--line); color: var(--accent); transition: background var(--t-fast), transform 120ms; }
.capture-btn:hover { background: var(--accent-soft); border-color: var(--line-strong); }
.capture-btn:active { transform: scale(0.94); }

.side-search { margin: 2px 12px 8px; width: auto; height: 32px; font-size: 12px; }
.side-search .clear-search { color: var(--faint); display: inline-flex; padding: 2px; border-radius: 4px; }
.side-search .clear-search:hover { color: var(--text); background: var(--accent-soft); }
.side-scroll { flex: 1; min-height: 0; overflow-y: auto; overflow-x: hidden; padding: 0 8px 10px; overscroll-behavior: contain; scrollbar-gutter: stable; }
.side-top, .side-search, .side-foot { flex-shrink: 0; }

.nav-list { display: flex; flex-direction: column; gap: 1px; }
.nav-list button, .folder-row, .subject-item, .sec-head, .foot-btn {
  display: flex; align-items: center; gap: 9px; width: 100%; height: 31px; padding: 0 9px; border-radius: 8px;
  color: var(--text-2); font-size: 13px; text-align: left; transition: background var(--t-fast), color var(--t-fast);
}
.nav-list button:hover, .folder-row:hover, .subject-item:hover, .sec-head:hover, .foot-btn:hover { background: var(--accent-softer); color: var(--text); }
.nav-list button.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.nav-list button :deep(svg) { flex-shrink: 0; opacity: .85; }
.row-count { margin-left: auto; font-size: 11px; color: var(--faint); font-weight: 500; font-variant-numeric: tabular-nums; }
.badge { margin-left: auto; min-width: 19px; height: 18px; padding: 0 6px; border-radius: 99px; font-size: 10.5px; font-weight: 700; display: inline-flex; align-items: center; justify-content: center; background: var(--field); color: var(--muted); }
.badge.amber { background: var(--amber-soft); color: var(--amber); }

.side-divider { height: 1px; margin: 9px 6px; background: var(--line); }
.tree-sec { margin-bottom: 2px; }
.sec-head { height: 28px; font-size: 11.5px; font-weight: 700; color: var(--faint); letter-spacing: .08em; padding: 0 5px; gap: 5px; cursor: pointer; }
.sec-head:hover { background: transparent; color: var(--muted); }
.chev { transition: transform var(--t) var(--ease); }
.chev.closed { transform: rotate(-90deg); }
.sec-count { font-weight: 500; opacity: .7; letter-spacing: 0; margin-left: 2px; }
.sec-action { margin-left: auto; width: 22px; height: 22px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; color: var(--faint); }
.sec-action:hover { background: var(--accent-soft); color: var(--accent); }
.sec-action.text { width: auto; padding: 0 6px; font-size: 11px; font-weight: 500; letter-spacing: 0; }
.sec-body { padding: 1px 0 4px; }

.subject-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 1px 4px; }
.subject-item { height: 27px; font-size: 12.5px; padding: 0 7px; gap: 6px; }
.subject-item.empty { opacity: .48; }
.subject-item.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.dot { width: 7px; height: 7px; border-radius: 50%; flex-shrink: 0; box-shadow: 0 0 0 2px color-mix(in srgb, currentColor 10%, transparent); }
.dot.sm { width: 5px; height: 5px; }
.subject-item .row-count { font-size: 10.5px; }
/* V11.0 自定义学科与拖拽归类 */
.subject-item { cursor: pointer; user-select: none; }
.subject-item.draggable { cursor: grab; }
.subject-item.draggable:active { cursor: grabbing; }
.subject-item.dragging, .folder-subject-row.dragging { opacity: .45; }
.subject-item.drag-over, .folder-subject-row.drag-over { background: var(--accent-soft); color: var(--accent); box-shadow: inset 0 0 0 1px var(--line-strong); }
.subject-grid { border-radius: 8px; transition: background var(--t-fast), box-shadow var(--t-fast); }
.subject-grid.drag-over { background: var(--accent-softer); box-shadow: inset 0 0 0 1px var(--line-strong); }
.subject-tip { padding: 3px 7px 1px; font-size: 10.5px; color: var(--faint); line-height: 1.5; }
.folder-subject-row { display: flex; align-items: center; gap: 6px; height: 27px; padding: 0 7px 0 32px; border-radius: 8px; color: var(--text-2); font-size: 12px; cursor: grab; user-select: none; transition: background var(--t-fast), color var(--t-fast); }
.folder-subject-row:active { cursor: grabbing; }
.folder-subject-row.child { padding-left: 49px; }
.folder-subject-row:hover { background: var(--accent-softer); color: var(--text); }
.folder-subject-row.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.folder-subject-row .label { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.folder-subject-row .row-count { margin-left: auto; font-size: 10.5px; color: var(--faint); }
.note-meta .type-tag { padding: 1px 4px; border-radius: 4px; background: var(--field); color: var(--muted); font-size: 10px; }
.note-meta .type-tag.knowledge { color: #63d7a8; background: color-mix(in srgb, #63d7a8 14%, transparent); }

.folder-row { height: 29px; font-size: 12.5px; gap: 7px; cursor: pointer; }
.folder-row.child { padding-left: 25px; }
.folder-row.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.folder-row.drag-over { background: var(--accent-soft); box-shadow: inset 0 0 0 1px var(--line-strong); }
.folder-row .label { flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.row-add { width: 20px; height: 20px; display: none; align-items: center; justify-content: center; border-radius: 5px; color: var(--muted); }
.folder-row:hover .row-add { display: inline-flex; }
.folder-row:hover .row-add + .row-count, .folder-row:hover .row-add ~ .row-count { display: none; }
.row-add:hover { background: var(--accent-soft); color: var(--accent); }
.folder-edit-row { padding: 4px 6px 6px; }
.folder-edit-row input { width: 100%; height: 29px; background: var(--field); border: 1px solid var(--line-strong); border-radius: 8px; padding: 0 9px; font-size: 12.5px; outline: none; color: var(--text); }
.folder-edit-row .hint { display: block; font-size: 10.5px; margin: 4px 2px 0; }
.tree-empty { display: block; padding: 5px 9px; font-size: 11.5px; color: var(--faint); text-align: left; }

.tag-cloud { display: flex; flex-wrap: wrap; gap: 5px; padding: 3px 5px 4px; }
.tag-chip { display: inline-flex; align-items: center; gap: 4px; height: 23px; padding: 0 8px; border-radius: 7px; background: var(--field); border: 1px solid var(--line); font-size: 11.5px; color: var(--muted); transition: all var(--t-fast); }
.tag-chip span { font-size: 10px; color: var(--faint); }
.tag-chip:hover { color: var(--text); border-color: var(--line-strong); }
.tag-chip.active { background: var(--accent-soft); color: var(--accent); border-color: transparent; }
.sec-head .spacer { flex: 1; }
.tag-manage { padding-top: 1px; }
.tag-chip.draggable { cursor: grab; user-select: none; }
.tag-chip.draggable:active { cursor: grabbing; }
.tag-chip.dragging { opacity: .45; }
.tag-group { margin-bottom: 2px; }
.tag-group-row { display: flex; align-items: center; gap: 5px; height: 28px; padding: 0 5px; border-radius: 8px; color: var(--text-2); font-size: 12.5px; cursor: pointer; transition: background var(--t-fast), color var(--t-fast), box-shadow var(--t-fast); }
.tag-group-row:hover { background: var(--accent-softer); color: var(--text); }
.tag-group-row.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.tag-group-row.drag-over { background: var(--accent-soft); box-shadow: inset 0 0 0 1px var(--line-strong); }
.tag-group-row .label { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.tg-toggle { width: 18px; height: 18px; display: inline-flex; align-items: center; justify-content: center; border-radius: 5px; color: var(--faint); flex-shrink: 0; }
.tg-toggle:hover { background: var(--accent-soft); color: var(--accent); }
.tg-dot { width: 7px; height: 7px; border-radius: 50%; flex-shrink: 0; opacity: .9; }
.tag-group-body { display: flex; flex-wrap: wrap; align-items: center; gap: 5px; min-height: 30px; margin: 1px 0 4px 12px; padding: 5px 5px 6px 9px; border-left: 1px dashed var(--line-strong); border-radius: 0 8px 8px 0; transition: background var(--t-fast), box-shadow var(--t-fast); }
.tag-group-body.drag-over { background: var(--accent-soft); box-shadow: inset 0 0 0 1px var(--line-strong); }
.tag-ungrouped { border-radius: 8px; padding: 1px 0 2px; transition: background var(--t-fast), box-shadow var(--t-fast); }
.tag-ungrouped.drag-over { background: var(--accent-softer); box-shadow: inset 0 0 0 1px var(--line-strong); }
.tg-ungrouped-title { display: flex; align-items: center; gap: 4px; padding: 4px 8px 0; font-size: 10.5px; color: var(--faint); letter-spacing: .04em; }
.tg-ungrouped-title span { opacity: .75; }
.tg-empty { display: inline-block; width: 100%; padding: 2px 2px; font-size: 10.5px; color: var(--faint); line-height: 1.5; }
.tag-cloud .tg-empty { padding: 4px 4px; }

.notes-sec .sec-head { margin-top: 2px; }
.note-list { display: flex; flex-direction: column; gap: 4px; padding: 2px 0 4px; }
.note-item { padding: 9px 10px 8px; border-radius: 11px; background: transparent; border: 1px solid transparent; cursor: pointer; transition: background var(--t-fast), border-color var(--t-fast), transform 120ms; position: relative; }
.note-item:focus-visible, .doc-item:focus-visible, .subject-item:focus-visible, .folder-row:focus-visible, .folder-subject-row:focus-visible, .tag-group-row:focus-visible, .sec-head:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
.note-item:hover { background: var(--card-2); border-color: var(--line); }
.note-item.active { background: linear-gradient(135deg, var(--accent-soft), var(--accent-softer)); border-color: var(--line-strong); box-shadow: 0 4px 16px rgba(0, 0, 0, 0.14); }
.note-item.active::before { content: ""; position: absolute; left: -1px; top: 12px; bottom: 12px; width: 3px; border-radius: 3px; background: var(--accent); }
.note-item.trashed { opacity: .72; }
.note-top { display: flex; align-items: center; gap: 7px; margin-bottom: 4px; }
.note-dot { width: 6px; height: 6px; border-radius: 50%; flex-shrink: 0; }
.note-title { font-size: 13px; font-weight: 600; color: var(--text); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; flex: 1; }
.note-item.active .note-title { color: var(--text); }
.fav-star { color: var(--amber); flex-shrink: 0; }
.note-preview { font-size: 11.5px; color: var(--muted); line-height: 1.45; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; margin-bottom: 5px; }
.note-meta { display: flex; align-items: center; gap: 4px; font-size: 10.5px; color: var(--faint); }
.note-meta .sep { opacity: .6; }
.note-empty { display: flex; flex-direction: column; align-items: center; gap: 8px; padding: 22px 10px 14px; color: var(--faint); font-size: 12px; text-align: center; }
.note-empty p { margin: 0; }
.empty-orb { width: 42px; height: 42px; border-radius: 14px; background: var(--field); display: flex; align-items: center; justify-content: center; color: var(--faint); border: 1px solid var(--line); }

.side-foot { flex-shrink: 0; display: flex; align-items: center; gap: 4px; padding: 7px 10px 8px; border-top: 1px solid var(--line); background: var(--side-2); }
.foot-btn { flex: 1; height: 30px; justify-content: center; font-size: 12px; color: var(--muted); }

.ctx-mask { position: fixed; inset: 0; z-index: 200; }
.ctx-menu { position: fixed; z-index: 201; min-width: 190px; padding: 6px; background: var(--card); border: 1px solid var(--line-strong); border-radius: 12px; box-shadow: var(--shadow-lg); transform-origin: top left; }
.ctx-title { font-size: 11px; color: var(--faint); padding: 4px 9px 6px; max-width: 210px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ctx-item { display: flex; align-items: center; gap: 8px; width: 100%; height: 30px; padding: 0 9px; border-radius: 7px; font-size: 12.5px; color: var(--text-2); text-align: left; }
.ctx-item:hover { background: var(--accent-soft); color: var(--text); }
.ctx-item.danger { color: var(--danger); }
.ctx-item.danger:hover { background: var(--pink-soft); }
.ctx-sep { height: 1px; background: var(--line); margin: 5px 4px; }

.move-list { display: flex; flex-direction: column; gap: 3px; }
.move-row { display: flex; align-items: center; gap: 9px; height: 34px; padding: 0 10px; border-radius: 9px; font-size: 13px; color: var(--text-2); text-align: left; }
.move-row:hover { background: var(--accent-soft); color: var(--text); }
.move-row.active { background: var(--accent-soft); color: var(--accent); }
.move-row.child { padding-left: 30px; }

/* V11.0 资料库列表 */
.doc-list-wrap { display: flex; flex-direction: column; gap: 3px; padding: 2px 0 4px; }
.doc-item { display: flex; align-items: center; gap: 6px; height: 29px; padding: 0 6px 0 8px; border-radius: 8px; color: var(--text-2); font-size: 12px; cursor: pointer; border: 1px solid transparent; }
.doc-item:hover { background: var(--accent-softer); color: var(--text); }
.doc-item.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; border-color: var(--line-strong); }
.doc-item.error .doc-name { color: var(--danger); }
.doc-ico { flex-shrink: 0; color: var(--accent); opacity: .85; }
.doc-name { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.doc-st { font-size: 9.5px; padding: 1px 4px; border-radius: 4px; flex-shrink: 0; }
.doc-st.parsing { color: var(--amber); background: color-mix(in srgb, var(--amber) 15%, transparent); }
.doc-st.error { color: var(--danger); background: color-mix(in srgb, var(--danger) 14%, transparent); }
.doc-del { width: 18px; height: 18px; display: none; align-items: center; justify-content: center; border-radius: 5px; color: var(--faint); flex-shrink: 0; }
.doc-item:hover .doc-del { display: inline-flex; }
.doc-item:hover .row-count { display: none; }
.doc-del:hover { background: var(--pink-soft); color: var(--danger); }
.doc-import-row { display: flex; align-items: center; gap: 6px; height: 29px; padding: 0 9px; margin-top: 2px; border-radius: 8px; border: 1px dashed var(--line-strong); color: var(--muted); font-size: 11px; background: transparent; text-align: left; }
.doc-import-row:hover { color: var(--accent); border-color: var(--accent); background: var(--accent-softer); }
</style>