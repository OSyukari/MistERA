-- Seminar's White Rabbit Koyuki
local s,id=c6005,6005
function s.initial_effect(c)
	Era.SeminarLink(c,id)
	Era.MillenniumTrigger(c,id,s.place,nil,nil,false,true)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetDescription(aux.Stringid(id,2))
	e:SetRange(LOCATION_SZONE)
	e:SetCountLimit(1,id+200000)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetTarget(s.target)
	e:SetOperation(s.give)
	c:RegisterEffect(e)
end
function s.filter(c,tp)
	return c:IsType(TYPE_MONSTER) and c:IsCanBePlacedOnField(tp)
end
function s.place(e,tp)
	Era.MillenniumSelectPlace(e,tp,LOCATION_HAND+LOCATION_GRAVE,s.filter)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_SZONE)
end
function s.give(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not Duel.SpecialSummonStep(c,0,tp,1-tp,false,false,POS_FACEUP_ATTACK) then return end
	for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_CANNOT_BE_FUSION_MATERIAL,
		EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,
		EFFECT_CANNOT_BE_RITUAL_MATERIAL}) do
		local limit=Effect.CreateEffect(c)
		limit:SetType(EFFECT_TYPE_SINGLE)
		limit:SetCode(code)
		limit:SetValue(1)
		limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		limit:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE)
		c:RegisterEffect(limit,true)
	end
	Duel.SpecialSummonComplete()
end
