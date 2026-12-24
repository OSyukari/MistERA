--79730 ハーピィの愛の巣 (Harpie's Love Nest)
local s,id=GetID()
function s.initial_effect(c)
	--Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① Main Phase (HOPT), if you control a face-up female "Harpie" monster: add 1 female "Harpie" monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_FZONE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.thcon)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② Male "Harpie" monsters you control gain 200 ATK; opponent cannot target female "Harpie" monsters you control
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetRange(LOCATION_FZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(s.maletg)
	e2:SetValue(200)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e3:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e3:SetRange(LOCATION_FZONE)
	e3:SetTargetRange(LOCATION_MZONE,0)
	e3:SetTarget(s.femtg)
	e3:SetValue(aux.tgoval)
	c:RegisterEffect(e3)
	--Reaction (JP 79730 L159-179): End Phase breeding in the nest for each face-up female "Harpie" you control
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_FZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(s.reaccon)
	e4:SetOperation(s.reacop)
	c:RegisterEffect(e4)
end

function s.femharpie(c)
	return c:IsFaceup() and c:IsSetCard(SET_HARPIE) and Era.IsFemale(c)
end

function s.maleharpie(c)
	return c:IsFaceup() and c:IsSetCard(SET_HARPIE) and Era.IsMale(c)
end

function s.thcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.femharpie,tp,LOCATION_MZONE,0,1,nil)
end

function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsSetCard(SET_HARPIE) and Era.IsFemale(c) and c:IsAbleToHand()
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
end

function s.maletg(e,c)
	return c:IsSetCard(SET_HARPIE) and Era.IsMale(c)
end

function s.femtg(e,c)
	return c:IsSetCard(SET_HARPIE) and Era.IsFemale(c)
end

function s.reaccon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.maleharpie,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(s.femharpie,tp,LOCATION_MZONE,0,1,nil)
end

function s.reacop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local dragon=Duel.GetFirstMatchingCard(s.maleharpie,tp,LOCATION_MZONE,0,nil)
	if not dragon then return end
	local g=Duel.GetMatchingGroup(s.femharpie,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		Era.Trigger(c,"nest",tc,100,dragon)
	end
end
