-- Slave Prediction Princess Arrowsylph (59524)
-- JP 59524_隷占術姫アローシルフ.ERB
local s,id=GetID()
local SET_PP=SET_PREDICTIONPRINCESS or 0xcc
local SET_SPP=SET_SLAVE_PREDICTION_PRINCESS or 0xe76
local BIBLIO=59526

function s.initial_effect(c)
	aux.EnablePendulumAttribute(c)
	-- P① While opp controls no face-up monsters other than Bibliomuse, your Prediction Princess monsters can attack directly
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_DIRECT_ATTACK)
	e1:SetRange(LOCATION_SZONE)
	e1:SetTargetRange(LOCATION_MZONE,0)
	e1:SetCondition(s.dircon)
	e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_PP))
	c:RegisterEffect(e1)
	-- P② HOPT: SS 1 Prediction Princess from hand or face-up Extra Deck, then if you control Lv9 Prediction Princess, peek opp Deck top (optional bottom) and trigger peek if face-up Bibliomuse on field
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.pcon)
	e2:SetTarget(s.ptg)
	e2:SetOperation(s.pop)
	c:RegisterEffect(e2)
	-- M① On NS/SS or Ritual Tribute: send 1 Slave Prediction Princess Pendulum from Deck face-up to Extra Deck, then optionally place 1 Arrowsylph from field/Extra Deck in Pendulum Zone
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_TOEXTRA)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_SUMMON_SUCCESS)
	e3:SetCountLimit(1,id+100)
	e3:SetTarget(s.extg)
	e3:SetOperation(s.exop)
	c:RegisterEffect(e3)
	local e4=e3:Clone()
	e4:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e4)
	local e5=e3:Clone()
	e5:SetCode(EVENT_RELEASE)
	e5:SetCondition(s.relcon)
	c:RegisterEffect(e5)
end

function s.oppnonbib(c)
	return c:IsFaceup() and not c:IsCode(BIBLIO)
end
function s.dircon(e)
	local c=e:GetHandler()
	return c:IsFaceup() and not Duel.IsExistingMatchingCard(s.oppnonbib,c:GetControler(),0,LOCATION_MZONE,1,nil)
end

function s.pcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsFaceup()
end
function s.spfilter(c,e,tp)
	if not (c:IsSetCard(SET_PP) and c:IsType(TYPE_MONSTER)
		and not c:IsType(TYPE_FUSION+TYPE_SYNCHRO+TYPE_XYZ+TYPE_LINK)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)) then return false end
	if c:IsLocation(LOCATION_HAND) then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 end
	return c:IsFaceup() and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
end
function s.lv9pp(c)
	return c:IsFaceup() and c:IsSetCard(SET_PP) and c:IsLevel(9)
end
function s.bibliofilter(c)
	return c:IsFaceup() and c:IsCode(BIBLIO)
end
function s.ptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_HAND+LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_EXTRA)
end
function s.pop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_HAND+LOCATION_EXTRA,0,1,1,nil,e,tp)
	if #g==0 or Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)==0 then return end
	if Duel.IsExistingMatchingCard(s.lv9pp,tp,LOCATION_MZONE,0,1,nil) then
		if Duel.GetFieldGroupCount(tp,0,LOCATION_DECK)>0 then
			local dg=Duel.GetDecktopGroup(1-tp,1)
			Duel.ConfirmCards(tp,dg)
			if Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
				Duel.MoveSequence(dg:GetFirst(),SEQ_DECKBOTTOM)
			end
		end
		if Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) then
			Era.Trigger(c,"peek",nil,0,nil,tp)
		end
	end
end

function s.relcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsReason(REASON_RITUAL)
end
function s.exfilter(c)
	return c:IsSetCard(SET_SPP) and c:IsType(TYPE_PENDULUM)
end
function s.placefilter(c)
	return c:IsFaceup() and c:IsCode(id) and not c:IsForbidden()
end
function s.extg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.exfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,nil,1,tp,LOCATION_DECK)
end
function s.exop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_OPERATECARD)
	local g=Duel.SelectMatchingCard(tp,s.exfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g==0 or Duel.SendtoExtraP(g,nil,REASON_EFFECT)==0 then return end
	if (Duel.CheckLocation(tp,LOCATION_PZONE,0) or Duel.CheckLocation(tp,LOCATION_PZONE,1))
		and Duel.IsExistingMatchingCard(s.placefilter,tp,LOCATION_MZONE+LOCATION_EXTRA,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
		local pg=Duel.SelectMatchingCard(tp,s.placefilter,tp,LOCATION_MZONE+LOCATION_EXTRA,0,1,1,nil)
		if #pg>0 then
			Duel.MoveToField(pg:GetFirst(),tp,tp,LOCATION_PZONE,POS_FACEUP,true)
		end
	end
end
