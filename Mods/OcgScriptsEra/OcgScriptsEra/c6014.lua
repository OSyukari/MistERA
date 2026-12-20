-- Remedial Knights Serina
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,tr.watch,EVENT_DESTROYED,LOCATION_GRAVE,tr.self,tr.canSelf,s.destroyed,nil,EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP))
	for _,event in ipairs({EVENT_SUMMON_SUCCESS,EVENT_SPSUMMON_SUCCESS}) do
		c:RegisterEffect(tr.effect(c,2,tr.trigger,event,nil,s.search,s.canSearch))
	end
end
function s.destroyed(e,tp,eg)
	return Duel.GetTurnPlayer()==tp and eg:IsExists(function(c)
		return c:IsType(TYPE_MONSTER) and not c:IsSetCard(Era.SET_REMEDIALKNIGHTS)
	end,1,nil)
end
function s.filter(c)
	return c:IsSetCard(Era.SET_REMEDIALKNIGHTS) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.canSearch(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
function s.search(e,tp)
	if tr.search(tp,s.filter) then Duel.DiscardHand(tp,nil,1,1,REASON_EFFECT+REASON_DISCARD) end
end
