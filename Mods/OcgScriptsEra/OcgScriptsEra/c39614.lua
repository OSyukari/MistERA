--39614 寄成蜂パラサイドート (Parasidote Wasp)
local s,id=GetID()
function s.initial_effect(c)
	--① On Normal/Special Summon: generate 139614 (Lewd Parasite Paracide) into opponent's Deck, then place 1 "Parasite" Continuous Spell from Deck/GY face-up in your S&T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetOperation(s.sumop)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e1b)
	--② Mandatory when added from Deck to hand: gain 400 LP and Special Summon self in Attack Position
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_RECOVER+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_TO_HAND)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.spcon)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--③ Continuous (while Special Summoned): opponent's Lv<=2 Parasite Paracide / Lewd Parasite Paracide / Needle Burrower cannot be used as material and cannot be targeted for attacks
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_CANNOT_BE_FUSION_MATERIAL)
	e3:SetRange(LOCATION_MZONE)
	e3:SetTargetRange(0,LOCATION_MZONE)
	e3:SetCondition(s.lockcon)
	e3:SetTarget(s.locktg)
	e3:SetValue(1)
	c:RegisterEffect(e3)
	for _,code in ipairs({EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,EFFECT_CANNOT_BE_RITUAL_MATERIAL,EFFECT_CANNOT_SELECT_BATTLE_TARGET}) do
		local ek=e3:Clone()
		ek:SetCode(code)
		if code==EFFECT_CANNOT_SELECT_BATTLE_TARGET then
			ek:SetTargetRange(LOCATION_MZONE,0)
			ek:SetTarget(aux.TRUE)
			ek:SetValue(s.locktg)
		end
		c:RegisterEffect(ek)
	end
end

function s.csfilter(c,tp)
	return c:IsSetCard(SET_PARASITE) and c:IsType(TYPE_SPELL) and c:IsType(TYPE_CONTINUOUS) and not c:IsForbidden()
end
function s.sumop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local token=Duel.CreateToken(1-tp,139614)
	if token then
		Duel.SendtoDeck(token,1-tp,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.csfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,nil,tp)
		if #g>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
			local tc=g:Select(tp,1,1,nil):GetFirst()
			if tc then Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) end
		end
	end
	Era.Trigger(c,"parasite",nil,0,c)
end

function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_DECK)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,400)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Recover(tp,400,REASON_EFFECT)
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK)
	end
end

function s.lockcon(e)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_SPECIAL)
end
function s.locktg(e,c)
	return c:IsFaceup() and c:IsLevelBelow(2) and c:IsCode(27911549,139614,98162242)
end
