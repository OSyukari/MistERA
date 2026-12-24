-- 79925 Cosplay Area.alc (コスプレエリア.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	-- ① Activate: optionally add 1 ".alc" Spell from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② If an "E.R.A" Equip Spell is sent to GY: equip 1 "E.R.A" Equip Spell from GY to 1 face-up female monster
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_TO_GRAVE)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.eqcon)
	e2:SetTarget(s.eqtg)
	e2:SetOperation(s.eqop)
	c:RegisterEffect(e2)
	-- ③ All face-up monsters on the field become Cyberse and Female
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_CHANGE_RACE)
	e3:SetRange(LOCATION_FZONE)
	e3:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e3:SetValue(RACE_CYBERSE)
	c:RegisterEffect(e3)
	local e3b=Effect.CreateEffect(c)
	e3b:SetType(EFFECT_TYPE_FIELD)
	e3b:SetCode(EFFECT_ERA_GENDER)
	e3b:SetRange(LOCATION_FZONE)
	e3b:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e3b:SetValue(ERA_GENDER_FEMALE)
	c:RegisterEffect(e3b)
	-- ③ ".alc" monsters gain 200 ATK/DEF per "E.R.A" Equip Spell you control; non-".alc" lose 200 ATK/DEF
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_UPDATE_ATTACK)
	e4:SetRange(LOCATION_FZONE)
	e4:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e4:SetTarget(s.alctg)
	e4:SetValue(s.upval)
	c:RegisterEffect(e4)
	local e4b=e4:Clone()
	e4b:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e4b)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_FIELD)
	e5:SetCode(EFFECT_UPDATE_ATTACK)
	e5:SetRange(LOCATION_FZONE)
	e5:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e5:SetTarget(s.nonalctg)
	e5:SetValue(s.downval)
	c:RegisterEffect(e5)
	local e5b=e5:Clone()
	e5b:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e5b)
end

function s.thfilter(c)
	return c:IsSetCard(SET_DOT_ALC) and c:IsType(TYPE_SPELL) and c:IsAbleToHand()
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	if Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
end

function s.tgfilter(c)
	return isEra(c) and c:IsType(TYPE_EQUIP)
end

function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.tgfilter,1,nil)
end

function s.femtarget(c,eq)
	return c:IsFaceup() and Era.IsFemale(c) and eq:CheckEquipTarget(c)
end

function s.gyeqfilter(c,tp)
	return isEra(c) and c:IsType(TYPE_EQUIP) and not c:IsForbidden()
		and Duel.IsExistingMatchingCard(s.femtarget,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,c)
end

function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.gyeqfilter,tp,LOCATION_GRAVE,0,1,nil,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_GRAVE)
end

function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local eq=Duel.SelectMatchingCard(tp,s.gyeqfilter,tp,LOCATION_GRAVE,0,1,1,nil,tp):GetFirst()
	if not eq then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,s.femtarget,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,eq):GetFirst()
	if tc then
		Duel.Equip(tp,eq,tc)
	end
end

function s.alctg(e,c)
	return c:IsSetCard(SET_DOT_ALC)
end

function s.nonalctg(e,c)
	return not c:IsSetCard(SET_DOT_ALC)
end

function s.eraeqonfield(c)
	return c:IsFaceup() and isEra(c) and c:IsType(TYPE_EQUIP)
end

function s.upval(e,c)
	return Duel.GetMatchingGroupCount(s.eraeqonfield,e:GetHandlerPlayer(),LOCATION_SZONE,0,nil)*200
end

function s.downval(e,c)
	return -Duel.GetMatchingGroupCount(s.eraeqonfield,e:GetHandlerPlayer(),LOCATION_SZONE,0,nil)*200
end
