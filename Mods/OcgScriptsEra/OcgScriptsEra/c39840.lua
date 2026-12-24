--39840 スタチューチュー・ゴルゴーン アレー (Sucking Statue Gorgon Alee)
local s,id=GetID()
local SET_SUCKING_STATUE=SET_SUCKING_STATUE or 0xe79
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b
local function addPlayerMalignant(p,delta)
	local cur=(Duel.GetFlagEffect(p,COUNTER_MALIGNANT)>0 and Duel.GetFlagEffectLabel(p,COUNTER_MALIGNANT) or 0)+(delta or 1)
	if cur<0 then cur=0 end
	if Duel.GetFlagEffect(p,COUNTER_MALIGNANT)==0 then
		Duel.RegisterFlagEffect(p,COUNTER_MALIGNANT,0,0,1,cur)
	else
		Duel.SetFlagEffectLabel(p,COUNTER_MALIGNANT,cur)
	end
	return cur
end
local function hasRuins(tp)
	return Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(79595) end,tp,LOCATION_FZONE,0,1,nil)
end

function s.initial_effect(c)
	--① Special Summon from hand if no face-up non-(EARTH Elemental) monsters (HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SPSUMMON_PROC)
	e1:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id,EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.spcon)
	c:RegisterEffect(e1)
	--② On Normal/Special Summon (HOPT): target 1 face-up monster; +1 Malignant Counter (+1 on opp if Ruins)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_CARD_TARGET)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.cttg)
	e2:SetOperation(s.ctop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Ignition (HOPT): add 1 Sucking Statue monster from Deck; lock non-EARTH monster effects
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+200000)
	e3:SetTarget(s.thtg)
	e3:SetOperation(s.thop)
	c:RegisterEffect(e3)
end

function s.cfilter(c)
	return c:IsFaceup() and not (c:IsAttribute(ATTRIBUTE_EARTH) and c:IsRace(RACE_ELEMENTAL))
end
function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and not Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_MZONE,0,1,nil)
end

function s.cttg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsFaceup() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g=Duel.SelectTarget(tp,Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,g,1,0,COUNTER_MALIGNANT)
end
function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsFaceup() and tc:IsRelateToEffect(e) then
		tc:EnableCounterPermit(COUNTER_MALIGNANT,LOCATION_ONFIELD)
		if tc:AddCounter(COUNTER_MALIGNANT,1) and hasRuins(tp) then
			addPlayerMalignant(1-tp,1)
		end
	end
end

function s.thfilter(c)
	return c:IsSetCard(SET_SUCKING_STATUE) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_ACTIVATE)
	e1:SetTargetRange(1,0)
	e1:SetValue(function(_,re) return re:IsActiveType(TYPE_MONSTER) and not re:GetHandler():IsAttribute(ATTRIBUTE_EARTH) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
