--79520 MAPPO.U 悪徳の身体検査 (MAPPO.U Unscrupulous Body Check)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT: Check opp EX Deck -> if E.R.A exists, send 1 from opp EX to GY -> check opp Deck -> if E.R.A exists, send 1 from opp Deck to GY -> check opp Hand -> if E.R.A exists, choose: send 1 from opp Hand to GY OR sexual service + opp draws 5
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② OPT GY Ignition: banish self -> send 1 Link Monster from your EX Deck to GY, then optionally plant a copy of 1 E.R.A monster from your EX Deck into opp's EX Deck (if so, rest of duel your Link Monsters' effects are negated)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.gytg)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local opp=1-tp
	local exg=Duel.GetFieldGroup(tp,0,LOCATION_EXTRA)
	if #exg>0 then Duel.ConfirmCards(tp,exg) end
	if not exg:IsExists(Era.IsEraCard,1,nil) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local sc1=exg:FilterSelect(tp,Card.IsAbleToGrave,1,1,nil)
	if #sc1==0 or Duel.SendtoGrave(sc1,REASON_EFFECT)==0 then return end

	local dg=Duel.GetFieldGroup(tp,0,LOCATION_DECK)
	if #dg>0 then Duel.ConfirmCards(tp,dg) end
	if not dg:IsExists(Era.IsEraCard,1,nil) then Duel.ShuffleDeck(opp) return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local sc2=dg:FilterSelect(tp,Card.IsAbleToGrave,1,1,nil)
	Duel.ShuffleDeck(opp)
	if #sc2==0 or Duel.SendtoGrave(sc2,REASON_EFFECT)==0 then return end

	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg>0 then Duel.ConfirmCards(tp,hg) end
	if not hg:IsExists(Era.IsEraCard,1,nil) then return end
	local canSend=hg:IsExists(Card.IsAbleToGrave,1,nil)
	local canDraw=Duel.IsPlayerCanDraw(opp,5)
	local op=0
	if canSend and canDraw then
		op=Duel.SelectOption(tp,aux.Stringid(id,2),aux.Stringid(id,3))
	elseif canSend then
		op=0
	elseif canDraw then
		op=1
	else
		return
	end
	if op==0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sc3=hg:FilterSelect(tp,Card.IsAbleToGrave,1,1,nil)
		Duel.SendtoGrave(sc3,REASON_EFFECT)
	else
		Era.Trigger(c,"inspect",nil,5,c)
		Duel.ShuffleDeck(opp)
		Duel.Draw(opp,5,REASON_EFFECT)
	end
end

function s.lkfilter(c)
	return c:IsType(TYPE_LINK) and c:IsAbleToGrave()
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.lkfilter,tp,LOCATION_EXTRA,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_EXTRA)
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=Duel.SelectMatchingCard(tp,s.lkfilter,tp,LOCATION_EXTRA,0,1,1,nil):GetFirst()
	if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 then
		local erag=Duel.GetMatchingGroup(Era.IsEraCard,tp,LOCATION_EXTRA,0,nil)
		if #erag>0 and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONFIRM)
			local ec=erag:Select(tp,1,1,nil):GetFirst()
			if ec then
				local copy=Era.CreateCardCopy(1-tp,ec:GetOriginalCode(),Era.CopyIdentity(ec))
				if copy then
					Duel.SendtoDeck(copy,1-tp,SEQ_DECKSHUFFLE,REASON_EFFECT)
					local e1=Effect.CreateEffect(c)
					e1:SetType(EFFECT_TYPE_FIELD)
					e1:SetCode(EFFECT_DISABLE)
					e1:SetTargetRange(LOCATION_MZONE,0)
					e1:SetTarget(function(eff,mc) return mc:IsType(TYPE_LINK) end)
					Duel.RegisterEffect(e1,tp)
				end
			end
		end
	end
end
