-- Sweet Fruit of Unfeigned Faith
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,nil,nil,nil,nil,false))
	c:RegisterEffect(tr.effect(c,1,tr.watch,EVENT_TO_HAND,LOCATION_SZONE,s.search,s.canSearch,s.returned,s.reveal))
	c:RegisterEffect(tr.effect(c,1,tr.trigger,EVENT_TO_HAND,nil,s.search,s.canSearch,s.self,s.reveal))
	-- The alternative bounce cost is shared by Mari, Hinata and Sakurako in tr.bounce.
end
function s.returned(e,tp,eg)
	return eg:IsExists(function(c)
		return c:IsPreviousLocation(LOCATION_ONFIELD) and c:IsPreviousControler(tp)
			and c:IsLocation(LOCATION_HAND) and c:IsControler(tp)
	end,1,nil)
end
function s.self(e,tp)
	local c=e:GetHandler()
	return c:IsPreviousLocation(LOCATION_SZONE) and c:IsPreviousControler(tp) and c:IsPreviousPosition(POS_FACEUP)
end
function s.show(c) return c:IsSetCard(Era.SET_SISTERHOOD) and c:IsLevel(9) end
function s.reveal(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.show,tp,LOCATION_EXTRA,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONFIRM)
	Duel.ConfirmCards(1-tp,Duel.SelectMatchingCard(tp,s.show,tp,LOCATION_EXTRA,0,1,1,nil))
end
function s.filter(c) return c:IsSetCard(Era.SET_SISTERHOOD) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand() end
function s.canSearch(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
function s.search(e,tp) tr.search(tp,s.filter) end
