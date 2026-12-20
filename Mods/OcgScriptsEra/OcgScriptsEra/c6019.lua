-- Sisterhood Sakurako
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroProcedure(c,function(tc) return tc:IsSetCard(Era.SET_SISTERHOOD) end,
		aux.NonTuner(function(tc) return tc:IsLevel(3) and tr.nonExtra(tc) end),1)
	c:RegisterEffect(tr.effect(c,1,tr.trigger,EVENT_SPSUMMON_SUCCESS,nil,s.search,s.canSearch,
		function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_SYNCHRO) end))
	local e=tr.effect(c,2,tr.watch,EVENT_SPSUMMON_SUCCESS,LOCATION_MZONE,s.take,nil,nil,tr.bounceCost,EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DELAY)
	e:SetTarget(s.target)
	c:RegisterEffect(e)
end
function s.filter(c) return c:IsSetCard(Era.SET_TRINITY) and c:IsAbleToHand() end
function s.canSearch(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
function s.search(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.BASetCost(c,3)
		tr.search(tp,s.filter)
	end
	tr.lock(c,tp,true)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and chkc:IsControlerCanBeChanged() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsControlerCanBeChanged,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	Duel.SelectTarget(tp,Card.IsControlerCanBeChanged,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.take(e,tp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsControlerCanBeChanged() or Duel.GetControl(tc,tp)==0 then return end
	local c=e:GetHandler()
	tr.negate(c,tc)
	tr.apply(c,tc,EFFECT_SET_ATTACK_FINAL,0)
	tr.apply(c,tc,EFFECT_SET_DEFENSE_FINAL,0)
	Era.BASetCost(tc,3)
	tr.apply(c,tc,EFFECT_ADD_SETCODE,Era.SET_TRINITY)
end
