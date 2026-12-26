mergeInto(LibraryManager.library,{
  FilamentState: function(cm,flags,stance){
    if (typeof window !== 'undefined' && window.filamentState) window.filamentState(cm,flags,stance);
  }
});
