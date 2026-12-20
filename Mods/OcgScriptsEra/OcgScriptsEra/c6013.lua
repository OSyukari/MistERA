-- Justice Task Force President Tsurugi
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,tr.nonExtra,3,3)
	c:RegisterEffect(tr.effect(c,1,tr.trigger,EVENT_SPSUMMON_SUCCESS,nil,s.both,s.canDestroy,
		function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ) end))
	local e=tr.effect(c,2,tr.watch,EVENT_SPSUMMON_SUCCESS,LOCATION_MZONE,s.pop,nil,s.other,s.detach,EFFECT_FLAG_DELAY+EFFECT_FLAG_CARD_TARGET)
	e:SetTarget(s.target)
	c:RegisterEffect(e)
	c:RegisterEffect(tr.effect(c,3,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,EVENT_DESTROYED,LOCATION_MZONE,s.gain,nil,nil,nil,EFFECT_FLAG_DAMAGE_STEP,false))
end
function s.filter(c) return c:IsType(TYPE_MONSTER) and c:IsDestructable() end
function s.canDestroy(e,tp)
	return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(s.filter,tp,0,LOCATION_DECK,1,nil)
end
function s.both(e,tp)
	local g=Group.CreateGroup()
	for _,p in ipairs({tp,1-tp}) do
		Duel.Hint(HINT_SELECTMSG,p,HINTMSG_DESTROY)
		g:Merge(Duel.SelectMatchingCard(p,s.filter,p,LOCATION_DECK,0,1,1,nil))
	end
	Duel.Destroy(g,REASON_EFFECT)
end
function s.other(e,tp,eg) return #eg>(eg:IsContains(e:GetHandler()) and 1 or 0) end
function s.backrow(c) return c:GetSequence()<5 end
function s.detach(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) end
	if chk==0 then return Duel.IsExistingTarget(nil,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	Duel.SelectTarget(tp,nil,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.pop(e,tp)
	local tc=Duel.GetFirstTarget()
	local c=e:GetHandler()
	if tc and tc:IsRelateToEffect(e) and Duel.Destroy(tc,REASON_EFFECT)>0 and c:IsRelateToEffect(e)
		and c:CheckRemoveOverlayCard(tp,1,REASON_EFFECT) and Duel.IsExistingMatchingCard(s.backrow,tp,0,LOCATION_SZONE,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		c:RemoveOverlayCard(tp,1,1,REASON_EFFECT)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		Duel.Destroy(Duel.SelectMatchingCard(tp,s.backrow,tp,0,LOCATION_SZONE,1,1,nil),REASON_EFFECT)
	end
end
function s.gain(e,tp)
	Duel.Recover(tp,300,REASON_EFFECT)
	if e:GetHandler():IsRelateToEffect(e) then tr.apply(e:GetHandler(),e:GetHandler(),EFFECT_UPDATE_ATTACK,300) end
end
