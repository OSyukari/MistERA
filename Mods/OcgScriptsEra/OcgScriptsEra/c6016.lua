-- Remedial Knights Captain Mine
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,tr.nonExtra,3,3,function(g) return g:IsExists(Card.IsSetCard,1,nil,Era.SET_REMEDIALKNIGHTS) end)
	for _,code in ipairs({EVENT_SPSUMMON_SUCCESS,EVENT_BATTLE_DESTROYING}) do
		c:RegisterEffect(tr.effect(c,1,tr.trigger,code,nil,s.revive,s.canRevive,nil,nil,EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP))
	end
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e:SetRange(LOCATION_MZONE)
	e:SetCode(EFFECT_ONLY_BE_ATTACKED)
	c:RegisterEffect(e)
	local a=e:Clone()
	a:SetCode(EFFECT_UPDATE_ATTACK)
	a:SetValue(function(e) return 500*Duel.GetMatchingGroupCount(s.revived,e:GetHandlerPlayer(),LOCATION_MZONE,LOCATION_MZONE,nil) end)
	c:RegisterEffect(a)
	c:RegisterEffect(tr.effect(c,3,tr.watch,EVENT_SPSUMMON_SUCCESS,LOCATION_GRAVE,tr.self,tr.canSelf,tr.hasRevival))
end
function s.revived(c) return c:IsFaceup() and tr.fromGY(c) and not c:IsSetCard(Era.SET_REMEDIALKNIGHTS) end
function s.filter(c,e,tp)
	return not c:IsCode(id) and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE)
end
function s.canRevive(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,e,tp)
end
function s.revive(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP_DEFENSE) then
		local c=e:GetHandler()
		tr.apply(c,tc,EFFECT_CANNOT_ATTACK)
		if not tc:IsAttribute(ATTRIBUTE_LIGHT) then tr.negate(c,tc) end
		tr.returnLater(c,tc,tp)
		Duel.SpecialSummonComplete()
	end
end
